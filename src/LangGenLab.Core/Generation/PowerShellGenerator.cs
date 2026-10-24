using System.Diagnostics;
using System.Text.Json;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Generation;

/// <summary>
/// PowerShell を、PowerShell 7（pwsh）自身の公開パーサー（System.Management.Automation.Language.Parser）で解析する。
/// 字句（TokenKind・TokenFlags）と AST は本物。AST から先（LINQ 式ツリー → IL）は内部の仕組みなので、AST を生成物として見せる。
/// </summary>
public sealed class PowerShellGenerator : ILanguageGenerator
{
    private readonly ToolLocator _tools;

    public PowerShellGenerator(ToolLocator tools)
    {
        _tools = tools;
    }

    public async Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken)
    {
        var pwsh = await _tools.GetAsync("pwsh", cancellationToken).ConfigureAwait(false);
        return pwsh.Found ? ("pwsh", pwsh.Version) : null;
    }

    public async Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken)
    {
        var result = new GenerationResult { LangCode = "powershell" };
        var pwsh = await _tools.GetAsync("pwsh", cancellationToken).ConfigureAwait(false);
        if (!pwsh.Found)
        {
            result.Note = "PowerShell 7（pwsh）が見つかりません。入れると本物の構文木を表示できます。";
            return result;
        }

        var dir = _tools.WorkDirectory("powershell");
        GeneratorUtil.ResetDirectory(dir);

        // BOM 付き UTF-8 で保存する（Windows PowerShell 5.1 でも日本語を正しく読めるように）
        await File.WriteAllTextAsync(Path.Combine(dir, "lesson.ps1"), code, new System.Text.UTF8Encoding(true), cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(dir, "pshelper.ps1"), GeneratorUtil.Helper("pshelper.ps1"), new System.Text.UTF8Encoding(true), cancellationToken).ConfigureAwait(false);

        var watch = Stopwatch.StartNew();
        var analysis = await ProcessRunner.RunAsync(pwsh.Path!, ["-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", "pshelper.ps1", "-Path", "lesson.ps1"],
            dir, GeneratorUtil.CompileTimeout, cancellationToken).ConfigureAwait(false);
        result.IsReal = true;
        result.ToolName = "PowerShell のパーサー（System.Management.Automation.Language.Parser）";
        result.ToolVersion = pwsh.Version;
        result.CommandLine = "[Parser]::ParseFile('lesson.ps1', [ref]$tokens, [ref]$errors)";
        result.ElapsedMs = watch.ElapsedMilliseconds;
        if (analysis.ExitCode != 0 || !analysis.StdOut.TrimStart().StartsWith('{'))
        {
            result.Diagnostics.Add(new Diagnostic("error", "", GeneratorUtil.Clip(analysis.Combined, 2000), 1, 1));
            return result;
        }

        Apply(analysis.StdOut, result);

        if (result.Success && options.RunProgram)
        {
            var run = await ProcessRunner.RunAsync(pwsh.Path!, ["-NoLogo", "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-Command",
                "[Console]::OutputEncoding = [Text.UTF8Encoding]::new($false); & ./lesson.ps1"], dir, GeneratorUtil.RunTimeout, cancellationToken).ConfigureAwait(false);
            result.RunOutput = GeneratorUtil.Clip(run.TimedOut ? run.Combined + "\n（時間切れのため止めました）" : run.Combined);
            result.RunExitCode = run.ExitCode;
            result.RunElapsedMs = run.ElapsedMs;
        }

        return result;
    }

    public static void Apply(string json, GenerationResult result)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        foreach (var e in Array(root, "errors"))
        {
            result.Diagnostics.Add(new Diagnostic("error", e.GetProperty("id").GetString() ?? "", e.GetProperty("m").GetString() ?? "", e.GetProperty("l").GetInt32(), e.GetProperty("c").GetInt32()));
        }

        var tokens = new List<Token>();
        var tokenArtifact = new GeneratedArtifact
        {
            Title = "トークン（Tokenizer の本物の分類）",
            Kind = "Tokens",
            Description = "PowerShell のトークナイザーが付けた種類（Kind）と性質（TokenFlags）。同じ「-」でも演算子かパラメーター名かを、ここで見分けている。",
        };
        foreach (var t in Array(root, "tokens"))
        {
            var kind = t.GetProperty("k").GetString() ?? "";
            var flags = t.GetProperty("f").GetString() ?? "";
            var text = t.GetProperty("t").GetString() ?? "";
            var line = t.GetProperty("l").GetInt32();
            var tokenKind = kind switch
            {
                "NewLine" => TokenKind.NewLine,
                "Comment" => TokenKind.Comment,
                "Number" => TokenKind.Number,
                "StringLiteral" or "StringExpandable" or "HereStringLiteral" or "HereStringExpandable" => TokenKind.String,
                "Identifier" or "Generic" or "Variable" or "SplattedVariable" or "Parameter" => TokenKind.Identifier,
                "EndOfInput" => TokenKind.Unknown,
                _ when flags.Contains("Keyword", StringComparison.Ordinal) => TokenKind.Reserved,
                _ => TokenKind.Operator,
            };
            if (kind == "EndOfInput")
            {
                continue;
            }

            tokens.Add(new Token(tokenKind, kind == "NewLine" ? "\n" : text, line, t.GetProperty("c").GetInt32(), 0));
            if (kind != "NewLine")
            {
                tokenArtifact.Lines.Add(new GenLine($"{text,-24} {kind,-20} {flags}", line, "tokens"));
            }
        }

        result.CompilerTokens = tokens;
        result.CompilerTokenSource = "PowerShell 本物の字句（Parser が返す Token の Kind と TokenFlags）";

        var nodes = Array(root, "nodes").Select(n => (
            Id: n.GetProperty("id").GetInt32(),
            Parent: n.GetProperty("pid").GetInt32(),
            Node: new TreeNode(n.GetProperty("k").GetString() ?? "", n.GetProperty("l").GetString() ?? "", n.GetProperty("s").GetInt32(), n.GetProperty("e").GetInt32())))
            .ToList();
        var byId = nodes.ToDictionary(n => n.Id, n => n.Node);
        TreeNode? rootNode = null;
        foreach (var (id, parent, node) in nodes)
        {
            if (parent >= 0 && byId.TryGetValue(parent, out var p))
            {
                p.Children.Add(node);
            }
            else
            {
                rootNode ??= node;
            }
        }

        result.Tree = rootNode;
        result.TreeSource = "PowerShell 本物の構文木（ScriptBlockAst から FindAll でたどった AST）";

        var astArtifact = new GeneratedArtifact
        {
            Title = "AST（コンパイルの入力になる木）",
            Kind = "AST",
            Description = "PowerShell はこの木を LINQ 式ツリーに変換して実行する。行ごとに、その行から始まるノードを並べた。",
        };
        if (rootNode is not null)
        {
            Flatten(rootNode, 0, astArtifact);
            result.Artifacts.Add(astArtifact);
        }

        result.Artifacts.Add(tokenArtifact);
        result.Success = !result.HasErrors && rootNode is not null;
        result.SemanticFacts.Add($"AST のノード {nodes.Count} 個・トークン {tokens.Count} 個");
        if (root.TryGetProperty("version", out var version))
        {
            result.ToolVersion = version.GetString() ?? result.ToolVersion;
        }
    }

    private static void Flatten(TreeNode node, int depth, GeneratedArtifact artifact)
    {
        artifact.Lines.Add(new GenLine(new string(' ', depth * 2) + node.Kind + (node.Label.Length > 0 ? "  " + node.Label : ""), node.StartLine > 0 ? node.StartLine : null, "ast"));
        foreach (var child in node.Children)
        {
            Flatten(child, depth + 1, artifact);
        }
    }

    private static IEnumerable<JsonElement> Array(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out var value))
        {
            yield break;
        }

        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray())
            {
                yield return item;
            }
        }
        else if (value.ValueKind == JsonValueKind.Object)
        {
            yield return value;
        }
    }
}
