using System.Diagnostics;
using System.Text.Json;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Generation;

/// <summary>
/// Python を、PC に入っている CPython 自身の tokenize・ast・symtable・dis モジュールで解析する。
/// 字句・構文木・スコープ（シンボル表）・バイトコードは、すべて CPython が実際に作ったもの。
/// </summary>
public sealed class PythonGenerator : ILanguageGenerator
{
    private readonly ToolLocator _tools;

    public PythonGenerator(ToolLocator tools)
    {
        _tools = tools;
    }

    public async Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken)
    {
        var python = await _tools.GetAsync("python", cancellationToken).ConfigureAwait(false);
        return python.Found ? ("python", python.Version) : null;
    }

    public async Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken)
    {
        var result = new GenerationResult { LangCode = "python" };
        var python = await _tools.GetAsync("python", cancellationToken).ConfigureAwait(false);
        if (!python.Found)
        {
            result.Note = "Python が見つかりません。python.org の Python を入れると本物のバイトコードを生成できます。";
            return result;
        }

        var dir = _tools.WorkDirectory("python");
        GeneratorUtil.ResetDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "lesson.py"), code, new System.Text.UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(dir, "pyhelper.py"), GeneratorUtil.Helper("pyhelper.py"), cancellationToken).ConfigureAwait(false);

        var watch = Stopwatch.StartNew();
        var analysis = await ProcessRunner.RunAsync(python.Path!, ["-I", "-X", "utf8", "pyhelper.py", "lesson.py"], dir, GeneratorUtil.CompileTimeout, cancellationToken).ConfigureAwait(false);
        result.IsReal = true;
        result.ToolName = "CPython（tokenize・ast・symtable・dis）";
        result.ToolVersion = python.Version;
        result.CommandLine = "python -I -X utf8 pyhelper.py lesson.py（ast.parse → symtable → compile → dis.get_instructions）";
        result.ElapsedMs = watch.ElapsedMilliseconds;
        if (analysis.ExitCode != 0)
        {
            result.Diagnostics.Add(new Diagnostic("error", "", GeneratorUtil.Clip(analysis.Combined, 2000), 1, 1));
            return result;
        }

        Apply(analysis.StdOut, result);

        if (result.Success && options.RunProgram)
        {
            var run = await ProcessRunner.RunAsync(python.Path!, ["-I", "-X", "utf8", "lesson.py"], dir, GeneratorUtil.RunTimeout, cancellationToken).ConfigureAwait(false);
            result.RunOutput = GeneratorUtil.Clip(run.TimedOut ? run.Combined + "\n（時間切れのため止めました）" : run.Combined);
            result.RunExitCode = run.ExitCode;
            result.RunElapsedMs = run.ElapsedMs;
        }

        return result;
    }

    /// <summary>補助スクリプトの JSON を結果に写す。</summary>
    public static void Apply(string json, GenerationResult result)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
        {
            result.Diagnostics.Add(new Diagnostic("error", "SyntaxError", error.GetProperty("msg").GetString() ?? "", error.GetProperty("line").GetInt32(), 1));
        }

        var tokens = new List<Token>();
        foreach (var t in root.GetProperty("tokens").EnumerateArray())
        {
            var type = t[0].GetString() ?? "";
            var text = t[1].GetString() ?? "";
            var kind = type switch
            {
                "NAME" => TokenKind.Identifier,
                "NUMBER" => TokenKind.Number,
                "STRING" or "FSTRING_START" or "FSTRING_MIDDLE" or "FSTRING_END" or "TSTRING_START" or "TSTRING_MIDDLE" or "TSTRING_END" => TokenKind.String,
                "COMMENT" => TokenKind.Comment,
                "NEWLINE" or "NL" => TokenKind.NewLine,
                "INDENT" or "DEDENT" or "ENDMARKER" => TokenKind.Unknown,
                _ => TokenKind.Operator,
            };

            // INDENT / DEDENT は文字を持たない「見えないトークン」。名前を出して見えるようにする
            if (type is "INDENT" or "DEDENT" or "ENDMARKER")
            {
                text = "⟨" + type + "⟩";
            }

            tokens.Add(new Token(kind, text, t[2].GetInt32(), t[3].GetInt32() + 1, 0));
        }

        result.CompilerTokens = tokens;
        result.CompilerTokenSource = "CPython 本物の字句（tokenize モジュール。INDENT / DEDENT も見える）";

        if (root.TryGetProperty("ast", out var ast) && ast.ValueKind == JsonValueKind.Object)
        {
            result.Tree = ToTree(ast);
            result.TreeSource = "CPython 本物の構文木（ast モジュール）";
        }

        foreach (var fact in root.GetProperty("symbols").EnumerateArray())
        {
            result.SemanticFacts.Add(fact.GetString() ?? "");
        }

        var bytecode = new GeneratedArtifact
        {
            Title = "バイトコード（CPython の命令）",
            Kind = "Bytecode",
            Description = "評価ループが 1 つずつ実行する命令。LOAD_FAST は局所変数、LOAD_GLOBAL / LOAD_NAME はグローバルの名前、CALL は呼び出し。関数ごとに別のコードオブジェクトになる。左の番号はソースの行。",
        };
        foreach (var block in root.GetProperty("code").EnumerateArray())
        {
            var name = block.GetProperty("name").GetString() ?? "";
            bytecode.Lines.Add(new GenLine("コードオブジェクト " + name, null, name));
            foreach (var ins in block.GetProperty("ins").EnumerateArray())
            {
                int? line = ins[3].ValueKind == JsonValueKind.Number ? ins[3].GetInt32() : null;
                var text = $"  {ins[0].GetInt32(),4}  {ins[1].GetString(),-22} {ins[2].GetString()}".TrimEnd();
                bytecode.Lines.Add(new GenLine(text, line, name));
            }

            bytecode.Lines.Add(new GenLine("", null, name));
        }

        if (bytecode.Lines.Count > 0)
        {
            result.Artifacts.Add(bytecode);
        }

        result.Success = !result.HasErrors && bytecode.Lines.Count > 0;
        if (root.TryGetProperty("version", out var version))
        {
            result.ToolVersion = version.GetString() ?? result.ToolVersion;
        }
    }

    internal static TreeNode ToTree(JsonElement element)
    {
        var start = element.GetProperty("s").GetInt32();
        var end = element.GetProperty("e").GetInt32();
        var node = new TreeNode(element.GetProperty("k").GetString() ?? "", element.GetProperty("l").GetString() ?? "", start, Math.Max(start, end));
        foreach (var child in element.GetProperty("c").EnumerateArray())
        {
            node.Children.Add(ToTree(child));
        }

        // Module のように行番号を持たないノードは、子の範囲で表す
        if (node.StartLine == 0 && node.Children.Count > 0)
        {
            node.StartLine = node.Children.Where(c => c.StartLine > 0).Select(c => c.StartLine).DefaultIfEmpty(1).Min();
            node.EndLine = node.Children.Select(c => c.EndLine).DefaultIfEmpty(1).Max();
        }

        return node;
    }
}
