using System.Diagnostics;
using System.Text;
using LangGenLab.Core.Models;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.VisualBasic;
using CS = Microsoft.CodeAnalysis.CSharp.Syntax;
using Diagnostic = LangGenLab.Core.Models.Diagnostic;
using RoslynDiagnostic = Microsoft.CodeAnalysis.Diagnostic;
using VB = Microsoft.CodeAnalysis.VisualBasic.Syntax;

namespace LangGenLab.Core.Generation;

/// <summary>
/// C# と Visual Basic を、Microsoft 公式のコンパイラー（Roslyn）で本当にコンパイルする。
/// 構文木・コンパイラー自身の字句・意味解析の結果（型の決まり方）・IL・メタデータを取り出し、作った .dll を実行する。
/// </summary>
public sealed class RoslynGenerator : ILanguageGenerator
{
    private const int MaxTreeNodes = 2500;
    private static readonly Lazy<IReadOnlyList<MetadataReference>> References = new(LoadReferences);

    private readonly bool _isVb;
    private readonly ToolLocator _tools;

    public RoslynGenerator(bool visualBasic, ToolLocator tools)
    {
        _isVb = visualBasic;
        _tools = tools;
    }

    public static string CompilerVersion =>
        typeof(CSharpCompilation).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
            .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion.Split('+')[0]
        ?? typeof(CSharpCompilation).Assembly.GetName().Version?.ToString() ?? "?";

    public Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken) =>
        Task.FromResult<(string, string)?>(("Roslyn " + (_isVb ? "VisualBasic" : "CSharp"), CompilerVersion));

    public async Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken)
    {
        var result = new GenerationResult
        {
            LangCode = _isVb ? "vb" : "csharp",
            IsReal = true,
            ToolName = "Roslyn（Microsoft.CodeAnalysis." + (_isVb ? "VisualBasic" : "CSharp") + "）",
            ToolVersion = CompilerVersion,
        };
        var watch = Stopwatch.StartNew();
        byte[]? image = null;
        var isExe = false;

        await Task.Run(() =>
        {
            var tree = _isVb
                ? VisualBasicSyntaxTree.ParseText(code, new VisualBasicParseOptions(Microsoft.CodeAnalysis.VisualBasic.LanguageVersion.Latest), "Lesson.vb", Encoding.UTF8, cancellationToken)
                : CSharpSyntaxTree.ParseText(code, new CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Latest), "Lesson.cs", Encoding.UTF8, cancellationToken);

            result.Tree = ToTree(tree.GetRoot(cancellationToken));
            result.TreeSource = "コンパイラー本物の構文木（Roslyn の SyntaxTree）";
            result.CompilerTokens = ToTokens(tree.GetRoot(cancellationToken));
            result.CompilerTokenSource = "コンパイラー本物の字句（Roslyn の SyntaxToken とトリビア）";

            var optimization = options.Optimize ? OptimizationLevel.Release : OptimizationLevel.Debug;
            var compilation = CreateCompilation(tree, OutputKind.ConsoleApplication, optimization);
            if (compilation.GetDiagnostics(cancellationToken).Any(d => d.Id is "CS5001" or "BC30420"))
            {
                compilation = CreateCompilation(tree, OutputKind.DynamicallyLinkedLibrary, optimization);
            }
            else
            {
                isExe = true;
            }

            CollectSemanticFacts(compilation, tree, result, cancellationToken);

            using var pe = new MemoryStream();
            using var pdb = new MemoryStream();
            var emit = compilation.Emit(pe, pdb, options: new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb), cancellationToken: cancellationToken);
            foreach (var d in emit.Diagnostics.Where(d => d.Severity >= DiagnosticSeverity.Warning))
            {
                result.Diagnostics.Add(ToDiagnostic(d));
            }

            result.Success = emit.Success;
            if (emit.Success)
            {
                image = pe.ToArray();
                var disassembly = IlDisassembler.Disassemble(image, pdb.ToArray());
                result.Artifacts.Add(disassembly.Il);
                result.Artifacts.Add(disassembly.Metadata);
                result.SemanticFacts.Insert(0, $"生成したアセンブリ: 型 {disassembly.TypeCount} 個・本体のあるメソッド {disassembly.MethodCount} 個（{(isExe ? "実行ファイル" : "ライブラリ")}・{(options.Optimize ? "最適化あり（Release）" : "最適化なし（Debug）")}）");
            }
        }, cancellationToken).ConfigureAwait(false);

        result.ElapsedMs = watch.ElapsedMilliseconds;
        result.CommandLine = $"CSharpCompilation.Emit（OutputKind={(isExe ? "ConsoleApplication" : "DynamicallyLinkedLibrary")}, Optimization={(options.Optimize ? "Release" : "Debug")}）";
        if (_isVb)
        {
            result.CommandLine = result.CommandLine.Replace("CSharpCompilation", "VisualBasicCompilation", StringComparison.Ordinal);
        }

        if (image is not null && isExe && options.RunProgram)
        {
            await RunAsync(image, result, cancellationToken).ConfigureAwait(false);
        }
        else if (image is not null && !isExe)
        {
            result.RunOutput = "（Main が無いのでライブラリとして作りました。実行はしていません）";
        }

        return result;
    }

    private Compilation CreateCompilation(SyntaxTree tree, OutputKind kind, OptimizationLevel optimization)
    {
        if (_isVb)
        {
            return VisualBasicCompilation.Create("Lesson", [tree], References.Value,
                new VisualBasicCompilationOptions(kind, optimizationLevel: optimization, optionStrict: OptionStrict.On, optionInfer: true, optionExplicit: true)
                    .WithGlobalImports(GlobalImport.Parse("System", "System.Collections.Generic", "System.Linq")));
        }

        // dotnet new console と同じ「暗黙の using」（ImplicitUsings）を別ファイルとして足す
        return CSharpCompilation.Create("Lesson", [tree, ImplicitUsings], References.Value,
            new CSharpCompilationOptions(kind, optimizationLevel: optimization, nullableContextOptions: NullableContextOptions.Enable));
    }

    private static readonly SyntaxTree ImplicitUsings = CSharpSyntaxTree.ParseText(
        "global using System;\nglobal using System.Collections.Generic;\nglobal using System.IO;\nglobal using System.Linq;\n" +
        "global using System.Net.Http;\nglobal using System.Threading;\nglobal using System.Threading.Tasks;\n",
        new CSharpParseOptions(Microsoft.CodeAnalysis.CSharp.LanguageVersion.Latest), "GlobalUsings.g.cs", Encoding.UTF8);

    /// <summary>実行中の .NET ランタイムの参照（TRUSTED_PLATFORM_ASSEMBLIES）をコンパイルの参照にする。</summary>
    private static List<MetadataReference> LoadReferences()
    {
        var tpa = (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var wanted = tpa.Where(p =>
        {
            var name = Path.GetFileName(p);
            return name.StartsWith("System.", StringComparison.Ordinal) || name is "System.dll" or "mscorlib.dll" or "netstandard.dll"
                || name.StartsWith("Microsoft.VisualBasic", StringComparison.Ordinal) || name == "Microsoft.Win32.Primitives.dll";
        });
        return wanted.Where(p => !p.Contains("System.Windows.Forms", StringComparison.Ordinal) && !p.Contains("System.Private.Windows", StringComparison.Ordinal))
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p)).ToList();
    }

    private TreeNode ToTree(SyntaxNode root)
    {
        var count = 0;
        return Convert(root);

        TreeNode Convert(SyntaxNode node)
        {
            var span = node.GetLocation().GetLineSpan();
            var kind = KindName(node);
            var label = Label(node);
            var treeNode = new TreeNode(kind, label, span.StartLinePosition.Line + 1, span.EndLinePosition.Line + 1);
            count++;
            foreach (var child in node.ChildNodesAndTokens())
            {
                if (count >= MaxTreeNodes)
                {
                    treeNode.Children.Add(new TreeNode("…", "（多いので省略）", treeNode.StartLine, treeNode.EndLine));
                    break;
                }

                if (child.AsNode() is { } childNode)
                {
                    treeNode.Children.Add(Convert(childNode));
                }
                else
                {
                    var token = child.AsToken();
                    if (token.Span.Length == 0)
                    {
                        // 誤りのせいでコンパイラーが補った「欠けたトークン」も見せる（エラー回復の様子が分かる）
                        if (token.IsMissing)
                        {
                            var line = token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                            treeNode.Children.Add(new TreeNode(TokenKindName(token), "（欠けている）", line, line));
                            count++;
                        }

                        continue;
                    }

                    var tokenLine = token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    treeNode.Children.Add(new TreeNode(TokenKindName(token), token.Text, tokenLine, tokenLine));
                    count++;
                }
            }

            return treeNode;
        }
    }

    private string KindName(SyntaxNode node) => _isVb ? Microsoft.CodeAnalysis.VisualBasic.VisualBasicExtensions.Kind(node).ToString() : Microsoft.CodeAnalysis.CSharp.CSharpExtensions.Kind(node).ToString();

    private string TokenKindName(SyntaxToken token) => _isVb ? Microsoft.CodeAnalysis.VisualBasic.VisualBasicExtensions.Kind(token).ToString() : Microsoft.CodeAnalysis.CSharp.CSharpExtensions.Kind(token).ToString();

    private static string Label(SyntaxNode node)
    {
        var text = node switch
        {
            CS.ClassDeclarationSyntax c => c.Identifier.Text,
            CS.StructDeclarationSyntax s => s.Identifier.Text,
            CS.RecordDeclarationSyntax r => r.Identifier.Text,
            CS.InterfaceDeclarationSyntax i => i.Identifier.Text,
            CS.EnumDeclarationSyntax e => e.Identifier.Text,
            CS.MethodDeclarationSyntax m => m.Identifier.Text,
            CS.LocalFunctionStatementSyntax f => f.Identifier.Text,
            CS.PropertyDeclarationSyntax p => p.Identifier.Text,
            CS.VariableDeclaratorSyntax v => v.Identifier.Text,
            CS.ParameterSyntax p => p.Identifier.Text,
            CS.IdentifierNameSyntax n => n.Identifier.Text,
            CS.LiteralExpressionSyntax l => l.Token.Text,
            VB.ClassStatementSyntax c => c.Identifier.Text,
            VB.ModuleStatementSyntax m => m.Identifier.Text,
            VB.StructureStatementSyntax s => s.Identifier.Text,
            VB.MethodStatementSyntax m => m.Identifier.Text,
            VB.PropertyStatementSyntax p => p.Identifier.Text,
            VB.ModifiedIdentifierSyntax v => v.Identifier.Text,
            VB.IdentifierNameSyntax n => n.Identifier.Text,
            VB.LiteralExpressionSyntax l => l.Token.Text,
            _ => "",
        };
        return text.Length > 60 ? text[..60] + "…" : text;
    }

    private List<Token> ToTokens(SyntaxNode root)
    {
        var list = new List<Token>();
        foreach (var token in root.DescendantTokens(descendIntoTrivia: false))
        {
            foreach (var trivia in token.LeadingTrivia)
            {
                AddTrivia(trivia);
            }

            if (token.Span.Length > 0)
            {
                var pos = token.GetLocation().GetLineSpan().StartLinePosition;
                list.Add(new Token(ClassifyToken(token), token.Text, pos.Line + 1, pos.Character + 1, token.SpanStart));
            }

            foreach (var trivia in token.TrailingTrivia)
            {
                AddTrivia(trivia);
            }
        }

        return list;

        void AddTrivia(SyntaxTrivia trivia)
        {
            if (trivia.Span.Length == 0)
            {
                return;
            }

            var pos = trivia.GetLocation().GetLineSpan().StartLinePosition;
            var text = trivia.ToFullString();
            var kind = text.Contains('\n', StringComparison.Ordinal) ? TokenKind.NewLine
                : string.IsNullOrWhiteSpace(text) ? TokenKind.Whitespace
                : TokenKind.Comment;
            list.Add(new Token(kind, text, pos.Line + 1, pos.Character + 1, trivia.SpanStart));
        }
    }

    private TokenKind ClassifyToken(SyntaxToken token)
    {
        if (_isVb)
        {
            var vbKind = Microsoft.CodeAnalysis.VisualBasic.VisualBasicExtensions.Kind(token);
            if (Microsoft.CodeAnalysis.VisualBasic.SyntaxFacts.IsReservedKeyword(vbKind))
            {
                return TokenKind.Reserved;
            }

            if (Microsoft.CodeAnalysis.VisualBasic.SyntaxFacts.IsContextualKeyword(vbKind))
            {
                return TokenKind.Contextual;
            }

            return vbKind switch
            {
                Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.IdentifierToken => TokenKind.Identifier,
                Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.IntegerLiteralToken or Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.FloatingLiteralToken
                    or Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.DecimalLiteralToken => TokenKind.Number,
                Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.StringLiteralToken or Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.CharacterLiteralToken
                    or Microsoft.CodeAnalysis.VisualBasic.SyntaxKind.InterpolatedStringTextToken => TokenKind.String,
                _ => TokenKind.Operator,
            };
        }

        var kind = Microsoft.CodeAnalysis.CSharp.CSharpExtensions.Kind(token);
        if (Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsReservedKeyword(kind))
        {
            return TokenKind.Reserved;
        }

        if (Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsContextualKeyword(kind))
        {
            return TokenKind.Contextual;
        }

        return kind switch
        {
            Microsoft.CodeAnalysis.CSharp.SyntaxKind.IdentifierToken =>
                Microsoft.CodeAnalysis.CSharp.SyntaxFacts.GetContextualKeywordKind(token.Text) != Microsoft.CodeAnalysis.CSharp.SyntaxKind.None ? TokenKind.Contextual : TokenKind.Identifier,
            Microsoft.CodeAnalysis.CSharp.SyntaxKind.NumericLiteralToken => TokenKind.Number,
            Microsoft.CodeAnalysis.CSharp.SyntaxKind.StringLiteralToken or Microsoft.CodeAnalysis.CSharp.SyntaxKind.CharacterLiteralToken
                or Microsoft.CodeAnalysis.CSharp.SyntaxKind.InterpolatedStringTextToken or Microsoft.CodeAnalysis.CSharp.SyntaxKind.InterpolatedStringStartToken
                or Microsoft.CodeAnalysis.CSharp.SyntaxKind.InterpolatedStringEndToken => TokenKind.String,
            _ => TokenKind.Operator,
        };
    }

    /// <summary>意味解析の結果（名前がどの宣言を指し、式がどの型になったか）を、読める文で取り出す。</summary>
    private void CollectSemanticFacts(Compilation compilation, SyntaxTree tree, GenerationResult result, CancellationToken ct)
    {
        var model = compilation.GetSemanticModel(tree);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var node in tree.GetRoot(ct).DescendantNodes())
        {
            if (seen.Count >= 60)
            {
                break;
            }

            ISymbol? symbol = model.GetDeclaredSymbol(node, ct);
            if (symbol is null || symbol.IsImplicitlyDeclared)
            {
                continue;
            }

            var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
            var text = symbol switch
            {
                ILocalSymbol local => $"{line} 行: 局所変数 {local.Name} の型は {local.Type.ToDisplayString()}" + (IsImplicitlyTyped(node) ? "（var / 型推論で決まった）" : ""),
                IParameterSymbol p => $"{line} 行: 引数 {p.Name} の型は {p.Type.ToDisplayString()}",
                IMethodSymbol m => $"{line} 行: メソッド {m.ToDisplayString()}（戻り値 {m.ReturnType.ToDisplayString()}）",
                IFieldSymbol f => $"{line} 行: フィールド {f.Name} の型は {f.Type.ToDisplayString()}",
                IPropertySymbol p => $"{line} 行: プロパティ {p.Name} の型は {p.Type.ToDisplayString()}",
                INamedTypeSymbol t => $"{line} 行: 型 {t.ToDisplayString()}（{t.TypeKind}）",
                _ => null,
            };
            if (text is not null && seen.Add(text))
            {
                result.SemanticFacts.Add(text);
            }
        }

        // 呼び出しが、どのメソッド（オーバーロード）に決まったか
        foreach (var node in tree.GetRoot(ct).DescendantNodes())
        {
            if (seen.Count >= 90)
            {
                break;
            }

            if (node is CS.InvocationExpressionSyntax or VB.InvocationExpressionSyntax)
            {
                var info = model.GetSymbolInfo(node, ct);
                if (info.Symbol is IMethodSymbol method)
                {
                    var line = node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    var text = $"{line} 行: 呼び出し先は {method.ToDisplayString()}（オーバーロード解決の結果）";
                    if (seen.Add(text))
                    {
                        result.SemanticFacts.Add(text);
                    }
                }
            }
        }
    }

    private static bool IsImplicitlyTyped(SyntaxNode node) =>
        node.Parent is CS.VariableDeclarationSyntax { Type.IsVar: true }
        || (node is VB.ModifiedIdentifierSyntax && node.Parent is VB.VariableDeclaratorSyntax { AsClause: null });

    private static Diagnostic ToDiagnostic(RoslynDiagnostic d)
    {
        var pos = d.Location.GetLineSpan().StartLinePosition;
        return new Diagnostic(d.Severity == DiagnosticSeverity.Error ? "error" : "warning", d.Id,
            d.GetMessage(System.Globalization.CultureInfo.GetCultureInfo("ja-JP")), pos.Line + 1, pos.Character + 1);
    }

    private async Task RunAsync(byte[] image, GenerationResult result, CancellationToken cancellationToken)
    {
        var dotnet = await _tools.GetAsync("dotnet", cancellationToken).ConfigureAwait(false);
        if (!dotnet.Found)
        {
            result.RunOutput = "（dotnet が見つからないので実行できません）";
            return;
        }

        var dir = Path.Combine(_tools.WorkDirectory(result.LangCode), "run");
        GeneratorUtil.ResetDirectory(dir);
        await File.WriteAllBytesAsync(Path.Combine(dir, "Lesson.dll"), image, cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(dir, "Lesson.runtimeconfig.json"), RuntimeConfig(), cancellationToken).ConfigureAwait(false);
        var run = await ProcessRunner.RunAsync(dotnet.Path!, ["exec", "Lesson.dll"], dir, GeneratorUtil.RunTimeout, cancellationToken,
            new Dictionary<string, string> { ["DOTNET_CLI_UI_LANGUAGE"] = "ja", ["DOTNET_NOLOGO"] = "1" }).ConfigureAwait(false);
        result.RunOutput = GeneratorUtil.Clip(run.TimedOut ? run.Combined + "\n（時間切れのため止めました）" : run.Combined);
        result.RunExitCode = run.ExitCode;
        result.RunElapsedMs = run.ElapsedMs;
    }

    /// <summary>
    /// このアプリが動いているのと同じ .NET ランタイムで動かすための runtimeconfig.json。
    /// ［⑧ 実行環境］で新しい版（プレビューなど）の SDK だけを入れた場合も動くよう、より新しい版への繰り上げを許す。
    /// </summary>
    internal static string RuntimeConfig() =>
        "{\n  \"runtimeOptions\": {\n    \"tfm\": \"net" + Environment.Version.Major + "." + Environment.Version.Minor + "\",\n" +
        "    \"rollForward\": \"LatestMajor\",\n" +
        "    \"framework\": { \"name\": \"Microsoft.NETCore.App\", \"version\": \"" + Environment.Version.Major + "." + Environment.Version.Minor + ".0\" }\n  }\n}\n";
}
