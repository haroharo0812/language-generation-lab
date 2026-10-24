using System.Collections.Immutable;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Generation;

/// <summary>
/// .NET のアセンブリ（PE）から IL を読み、人が読める形にする小さな逆アセンブラー。
/// PDB があればシーケンスポイント（IL の何バイト目がソースの何行目か）を読み、IL の各行にソースの行番号を付ける。
/// C#・Visual Basic・F# のどれも同じ形式の IL になることを見せるのに使う。
/// </summary>
public static class IlDisassembler
{
    private static readonly Dictionary<short, OpCode> OneByte = [];
    private static readonly Dictionary<short, OpCode> TwoByte = [];

    static IlDisassembler()
    {
        foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
        {
            if (field.GetValue(null) is OpCode op)
            {
                if (op.Size == 1)
                {
                    OneByte[op.Value] = op;
                }
                else
                {
                    TwoByte[(short)(op.Value & 0xFF)] = op;
                }
            }
        }
    }

    public sealed record Result(GeneratedArtifact Il, GeneratedArtifact Metadata, int MethodCount, int TypeCount);

    public static Result Disassemble(byte[] peImage, byte[]? pdbImage, Func<string, bool>? includeType = null)
    {
        using var pe = new PEReader(ImmutableArray.Create(peImage));
        var md = pe.GetMetadataReader();
        MetadataReaderProvider? pdbProvider = null;
        MetadataReader? pdb = null;
        if (pdbImage is { Length: > 0 })
        {
            pdbProvider = MetadataReaderProvider.FromPortablePdbImage(ImmutableArray.Create(pdbImage));
            pdb = pdbProvider.GetMetadataReader();
        }

        try
        {
            var il = new GeneratedArtifact
            {
                Title = "IL（中間言語）",
                Kind = "IL",
                Description = "スタックマシンの命令。ld～ で値をスタックに積み、st～ で取り出して変数に入れ、call でメソッドを呼ぶ。左の番号は、その命令を作ったソースの行（PDB のシーケンスポイントから）。",
            };
            var meta = new GeneratedArtifact
            {
                Title = "メタデータ（型とメンバーの表）",
                Kind = "Metadata",
                Description = "アセンブリに入っている型・フィールド・メソッドの一覧。< > を含む名前はコンパイラーが自動で作ったもの（クロージャ・状態機械など）。",
            };

            var typeCount = 0;
            var methodCount = 0;
            foreach (var typeHandle in md.TypeDefinitions)
            {
                var type = md.GetTypeDefinition(typeHandle);
                var typeName = FullTypeName(md, typeHandle);
                if (typeName == "<Module>" || (includeType is not null && !includeType(typeName)))
                {
                    continue;
                }

                typeCount++;
                // < > を含む名前（C#）、$ を含む名前（VB の _Closure$__）、@ を含む名前（F# のクロージャ）はコンパイラーが作った型
                var generated = typeName.IndexOfAny(['<', '$', '@']) >= 0;
                meta.Lines.Add(new GenLine($"{TypeKind(md, type)} {typeName}{(generated ? "    ← コンパイラーが生成" : "")}", null, typeName));
                var baseType = type.BaseType.IsNil ? "" : TokenName(md, type.BaseType);
                if (baseType.Length > 0)
                {
                    meta.Lines.Add(new GenLine("    継承元: " + baseType, null, typeName));
                }

                foreach (var fieldHandle in type.GetFields())
                {
                    var field = md.GetFieldDefinition(fieldHandle);
                    var fieldType = field.DecodeSignature(new TypeNameProvider(md), null);
                    meta.Lines.Add(new GenLine($"    .field {Access(field.Attributes)}{((field.Attributes & FieldAttributes.Static) != 0 ? "static " : "")}{fieldType} {md.GetString(field.Name)}", null, typeName));
                }

                foreach (var methodHandle in type.GetMethods())
                {
                    var method = md.GetMethodDefinition(methodHandle);
                    var name = md.GetString(method.Name);
                    var signature = method.DecodeSignature(new TypeNameProvider(md), null);
                    var header = $"{((method.Attributes & MethodAttributes.Static) != 0 ? "static " : "")}{signature.ReturnType} {typeName}::{name}({string.Join(", ", signature.ParameterTypes)})";
                    meta.Lines.Add(new GenLine("    .method " + Access(method.Attributes) + header, null, typeName));
                    if (method.RelativeVirtualAddress == 0)
                    {
                        continue;
                    }

                    methodCount++;
                    var group = typeName + "::" + name;
                    il.Lines.Add(new GenLine(".method " + header, null, group));
                    var body = pe.GetMethodBody(method.RelativeVirtualAddress);
                    il.Lines.Add(new GenLine($"  .maxstack {body.MaxStack}", null, group));
                    if (!body.LocalSignature.IsNil)
                    {
                        var locals = md.GetStandaloneSignature(body.LocalSignature).DecodeLocalSignature(new TypeNameProvider(md), null);
                        if (locals.Length > 0)
                        {
                            il.Lines.Add(new GenLine("  .locals (" + string.Join(", ", locals.Select((t, i) => $"[{i}] {t}")) + ")", null, group));
                        }
                    }

                    var points = pdb is null ? [] : SequencePoints(pdb, methodHandle);
                    foreach (var (offset, text) in Decode(md, body.GetILBytes() ?? []))
                    {
                        il.Lines.Add(new GenLine("  " + text, LineAt(points, offset), group));
                    }

                    il.Lines.Add(new GenLine("", null, group));
                }
            }

            return new Result(il, meta, methodCount, typeCount);
        }
        finally
        {
            pdbProvider?.Dispose();
        }
    }

    /// <summary>そのメソッドのシーケンスポイント（隠しポイントは除く）。</summary>
    private static List<(int Offset, int Line)> SequencePoints(MetadataReader pdb, MethodDefinitionHandle method)
    {
        var list = new List<(int, int)>();
        var debug = pdb.GetMethodDebugInformation(method.ToDebugInformationHandle());
        foreach (var point in debug.GetSequencePoints())
        {
            list.Add((point.Offset, point.IsHidden ? -1 : point.StartLine));
        }

        return list.OrderBy(p => p.Item1).ToList();
    }

    private static int? LineAt(List<(int Offset, int Line)> points, int offset)
    {
        int? line = null;
        foreach (var (o, l) in points)
        {
            if (o > offset)
            {
                break;
            }

            line = l < 0 ? null : l;
        }

        return line;
    }

    /// <summary>IL のバイト列を命令ごとに読む。</summary>
    public static IEnumerable<(int Offset, string Text)> Decode(MetadataReader md, byte[] il)
    {
        var i = 0;
        while (i < il.Length)
        {
            var start = i;
            OpCode op;
            if (il[i] == 0xFE && i + 1 < il.Length)
            {
                op = TwoByte.TryGetValue(il[i + 1], out var two) ? two : OpCodes.Nop;
                i += 2;
            }
            else
            {
                op = OneByte.TryGetValue(il[i], out var one) ? one : OpCodes.Nop;
                i += 1;
            }

            var operand = "";
            switch (op.OperandType)
            {
                case OperandType.InlineNone:
                    break;
                case OperandType.ShortInlineBrTarget:
                    operand = Label(i + 1 + (sbyte)il[i]);
                    i += 1;
                    break;
                case OperandType.InlineBrTarget:
                    operand = Label(i + 4 + BitConverter.ToInt32(il, i));
                    i += 4;
                    break;
                case OperandType.ShortInlineI:
                    operand = (op == OpCodes.Ldc_I4_S ? (int)(sbyte)il[i] : il[i]).ToString(CultureInfo.InvariantCulture);
                    i += 1;
                    break;
                case OperandType.ShortInlineVar:
                    operand = il[i].ToString(CultureInfo.InvariantCulture);
                    i += 1;
                    break;
                case OperandType.InlineVar:
                    operand = BitConverter.ToUInt16(il, i).ToString(CultureInfo.InvariantCulture);
                    i += 2;
                    break;
                case OperandType.InlineI:
                    operand = BitConverter.ToInt32(il, i).ToString(CultureInfo.InvariantCulture);
                    i += 4;
                    break;
                case OperandType.InlineI8:
                    operand = BitConverter.ToInt64(il, i).ToString(CultureInfo.InvariantCulture);
                    i += 8;
                    break;
                case OperandType.ShortInlineR:
                    operand = BitConverter.ToSingle(il, i).ToString("R", CultureInfo.InvariantCulture);
                    i += 4;
                    break;
                case OperandType.InlineR:
                    operand = BitConverter.ToDouble(il, i).ToString("R", CultureInfo.InvariantCulture);
                    i += 8;
                    break;
                case OperandType.InlineString:
                {
                    var token = BitConverter.ToInt32(il, i);
                    i += 4;
                    operand = "\"" + Escape(md.GetUserString(MetadataTokens.UserStringHandle(token & 0x00FFFFFF))) + "\"";
                    break;
                }

                case OperandType.InlineSwitch:
                {
                    var count = BitConverter.ToInt32(il, i);
                    i += 4;
                    var baseOffset = i + (count * 4);
                    var targets = new List<string>();
                    for (var k = 0; k < count; k++)
                    {
                        targets.Add(Label(baseOffset + BitConverter.ToInt32(il, i)));
                        i += 4;
                    }

                    operand = "(" + string.Join(", ", targets) + ")";
                    break;
                }

                case OperandType.InlineMethod:
                case OperandType.InlineField:
                case OperandType.InlineType:
                case OperandType.InlineTok:
                case OperandType.InlineSig:
                {
                    var token = BitConverter.ToInt32(il, i);
                    i += 4;
                    operand = TokenName(md, MetadataTokens.EntityHandle(token));
                    break;
                }

                default:
                    i += op.OperandType == OperandType.InlineI8 || op.OperandType == OperandType.InlineR ? 8 : 4;
                    break;
            }

            yield return (start, $"{Label(start)}: {op.Name,-12} {operand}".TrimEnd());
        }
    }

    private static string Label(int offset) => "IL_" + offset.ToString("x4", CultureInfo.InvariantCulture);

    private static string Escape(string text) => text.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal).Replace("\r", "\\r", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);

    private static string TypeKind(MetadataReader md, TypeDefinition type)
    {
        if ((type.Attributes & TypeAttributes.Interface) != 0)
        {
            return ".interface";
        }

        var baseName = type.BaseType.IsNil ? "" : TokenName(md, type.BaseType);
        return baseName switch
        {
            "System.ValueType" => ".struct",
            "System.Enum" => ".enum",
            "System.MulticastDelegate" => ".delegate",
            _ => ".class",
        };
    }

    private static string Access(MethodAttributes attributes) => (attributes & MethodAttributes.MemberAccessMask) switch
    {
        MethodAttributes.Public => "public ",
        MethodAttributes.Private => "private ",
        MethodAttributes.Family => "protected ",
        MethodAttributes.Assembly => "internal ",
        _ => "",
    };

    private static string Access(FieldAttributes attributes) => (attributes & FieldAttributes.FieldAccessMask) switch
    {
        FieldAttributes.Public => "public ",
        FieldAttributes.Private => "private ",
        FieldAttributes.Family => "protected ",
        FieldAttributes.Assembly => "internal ",
        _ => "",
    };

    internal static string FullTypeName(MetadataReader md, TypeDefinitionHandle handle)
    {
        var type = md.GetTypeDefinition(handle);
        var name = md.GetString(type.Name);
        var declaring = type.GetDeclaringType();
        if (!declaring.IsNil)
        {
            return FullTypeName(md, declaring) + "/" + name;
        }

        var ns = md.GetString(type.Namespace);
        return ns.Length == 0 ? name : ns + "." + name;
    }

    internal static string TokenName(MetadataReader md, EntityHandle handle)
    {
        try
        {
            switch (handle.Kind)
            {
                case HandleKind.TypeDefinition:
                    return FullTypeName(md, (TypeDefinitionHandle)handle);
                case HandleKind.TypeReference:
                {
                    var tr = md.GetTypeReference((TypeReferenceHandle)handle);
                    var ns = md.GetString(tr.Namespace);
                    var name = md.GetString(tr.Name);
                    if (tr.ResolutionScope.Kind == HandleKind.TypeReference)
                    {
                        return TokenName(md, (EntityHandle)tr.ResolutionScope) + "/" + name;
                    }

                    return ns.Length == 0 ? name : ns + "." + name;
                }

                case HandleKind.TypeSpecification:
                    return md.GetTypeSpecification((TypeSpecificationHandle)handle).DecodeSignature(new TypeNameProvider(md), null);
                case HandleKind.MethodDefinition:
                {
                    var method = md.GetMethodDefinition((MethodDefinitionHandle)handle);
                    var sig = method.DecodeSignature(new TypeNameProvider(md), null);
                    return $"{sig.ReturnType} {FullTypeName(md, method.GetDeclaringType())}::{md.GetString(method.Name)}({string.Join(", ", sig.ParameterTypes)})";
                }

                case HandleKind.FieldDefinition:
                {
                    var field = md.GetFieldDefinition((FieldDefinitionHandle)handle);
                    return $"{field.DecodeSignature(new TypeNameProvider(md), null)} {FullTypeName(md, field.GetDeclaringType())}::{md.GetString(field.Name)}";
                }

                case HandleKind.MemberReference:
                {
                    var member = md.GetMemberReference((MemberReferenceHandle)handle);
                    var parent = TokenName(md, member.Parent);
                    var name = md.GetString(member.Name);
                    if (member.GetKind() == MemberReferenceKind.Method)
                    {
                        var sig = member.DecodeMethodSignature(new TypeNameProvider(md), null);
                        return $"{sig.ReturnType} {parent}::{name}({string.Join(", ", sig.ParameterTypes)})";
                    }

                    return $"{member.DecodeFieldSignature(new TypeNameProvider(md), null)} {parent}::{name}";
                }

                case HandleKind.MethodSpecification:
                {
                    var spec = md.GetMethodSpecification((MethodSpecificationHandle)handle);
                    var args = spec.DecodeSignature(new TypeNameProvider(md), null);
                    var text = TokenName(md, spec.Method);

                    // 型引数はメソッド名の直後に置く（例: AppendFormatted<int32>(!!0)）
                    var colons = text.IndexOf("::", StringComparison.Ordinal);
                    var paren = colons < 0 ? -1 : text.IndexOf('(', colons);
                    var typeArgs = "<" + string.Join(", ", args) + ">";
                    return paren < 0 ? text + typeArgs : text.Insert(paren, typeArgs);
                }

                case HandleKind.StandaloneSignature:
                    return "(シグネチャ)";
                default:
                    return handle.Kind.ToString();
            }
        }
        catch (BadImageFormatException)
        {
            return "(読めないトークン)";
        }
    }

    /// <summary>型の署名を「int32」「string」「class System.Collections.Generic.List`1&lt;int32&gt;」のような名前にする。</summary>
    private sealed class TypeNameProvider : ISignatureTypeProvider<string, object?>
    {
        private readonly MetadataReader _md;

        public TypeNameProvider(MetadataReader md)
        {
            _md = md;
        }

        public string GetPrimitiveType(PrimitiveTypeCode typeCode) => typeCode switch
        {
            PrimitiveTypeCode.Boolean => "bool",
            PrimitiveTypeCode.Byte => "uint8",
            PrimitiveTypeCode.Char => "char",
            PrimitiveTypeCode.Double => "float64",
            PrimitiveTypeCode.Int16 => "int16",
            PrimitiveTypeCode.Int32 => "int32",
            PrimitiveTypeCode.Int64 => "int64",
            PrimitiveTypeCode.IntPtr => "native int",
            PrimitiveTypeCode.Object => "object",
            PrimitiveTypeCode.SByte => "int8",
            PrimitiveTypeCode.Single => "float32",
            PrimitiveTypeCode.String => "string",
            PrimitiveTypeCode.TypedReference => "typedref",
            PrimitiveTypeCode.UInt16 => "uint16",
            PrimitiveTypeCode.UInt32 => "uint32",
            PrimitiveTypeCode.UInt64 => "uint64",
            PrimitiveTypeCode.UIntPtr => "native uint",
            PrimitiveTypeCode.Void => "void",
            _ => typeCode.ToString(),
        };

        public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte rawTypeKind) => FullTypeName(reader, handle);

        public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte rawTypeKind) => TokenName(reader, handle);

        public string GetTypeFromSpecification(MetadataReader reader, object? genericContext, TypeSpecificationHandle handle, byte rawTypeKind) =>
            reader.GetTypeSpecification(handle).DecodeSignature(this, genericContext);

        public string GetSZArrayType(string elementType) => elementType + "[]";

        public string GetArrayType(string elementType, ArrayShape shape) => elementType + "[" + new string(',', shape.Rank - 1) + "]";

        public string GetByReferenceType(string elementType) => elementType + "&";

        public string GetPointerType(string elementType) => elementType + "*";

        public string GetPinnedType(string elementType) => elementType + " pinned";

        public string GetGenericInstantiation(string genericType, ImmutableArray<string> typeArguments) => genericType + "<" + string.Join(", ", typeArguments) + ">";

        public string GetGenericMethodParameter(object? genericContext, int index) => "!!" + index.ToString(CultureInfo.InvariantCulture);

        public string GetGenericTypeParameter(object? genericContext, int index) => "!" + index.ToString(CultureInfo.InvariantCulture);

        public string GetFunctionPointerType(MethodSignature<string> signature) => "method " + signature.ReturnType + " *(" + string.Join(", ", signature.ParameterTypes) + ")";

        public string GetModifiedType(string modifier, string unmodifiedType, bool isRequired) => unmodifiedType;

        public string GetTypeFromSerializedName(string name) => name;

        public PrimitiveTypeCode GetUnderlyingEnumType(string type) => PrimitiveTypeCode.Int32;

        public bool IsSystemType(string type) => type == "System.Type";

        public string GetSystemType() => "System.Type";
    }
}
