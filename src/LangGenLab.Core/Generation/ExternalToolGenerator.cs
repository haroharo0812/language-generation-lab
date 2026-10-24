using System.Diagnostics;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Generation;

/// <summary>
/// Go・Rust・Ruby・PHP。公式ツールがこの PC にあれば、公式のコマンドで中間表現を出させて、そのまま表示する。
/// 無ければ（多くの場合）図解で学ぶ。ツールを入れる操作はしない（低スペックの PC の容量と時間に配慮）。
/// </summary>
public sealed class ExternalToolGenerator : ILanguageGenerator
{
    private readonly ToolLocator _tools;
    private readonly string _langCode;

    public ExternalToolGenerator(string langCode, ToolLocator tools)
    {
        _langCode = langCode;
        _tools = tools;
    }

    private string ToolName => _langCode switch
    {
        "go" => "go",
        "rust" => "rustc",
        "ruby" => "ruby",
        "php" => "php",
        _ => "",
    };

    public async Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken)
    {
        if (ToolName.Length == 0)
        {
            return null;
        }

        var tool = await _tools.GetAsync(ToolName, cancellationToken).ConfigureAwait(false);
        return tool.Found ? (ToolName, tool.Version) : null;
    }

    public async Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken)
    {
        var result = new GenerationResult { LangCode = _langCode };
        if (ToolName.Length == 0)
        {
            result.Note = "この言語の公式ツールは Oracle Database の中で動くため、この PC だけでは本物を生成できません。図解と、本アプリの字句解析・構造解析で学びます。";
            return result;
        }

        var tool = await _tools.GetAsync(ToolName, cancellationToken).ConfigureAwait(false);
        if (!tool.Found)
        {
            result.Note = $"{ToolName} がこの PC に見つからないため、図解と本アプリの字句解析・構造解析で学びます。公式ツールを入れて PATH を通すと、次回から本物の生成物を表示します。";
            return result;
        }

        var dir = _tools.WorkDirectory(_langCode);
        GeneratorUtil.ResetDirectory(dir);
        var file = _langCode switch { "go" => "main.go", "rust" => "main.rs", "ruby" => "main.rb", _ => "main.php" };
        await File.WriteAllTextAsync(Path.Combine(dir, file), code, new System.Text.UTF8Encoding(false), cancellationToken).ConfigureAwait(false);

        var (args, title, description) = _langCode switch
        {
            "go" => (new[] { "build", "-gcflags=-S", "-o", "main.exe", file }, "アセンブリ（go build -gcflags=-S）", "Go のコンパイラーが SSA から作った機械語の命令（Go のアセンブリ記法）。"),
            "rust" => (["--emit=mir,link", "-o", "main.exe", file], "MIR（rustc --emit=mir）", "借用検査や最適化に使う中水準の中間表現。基本ブロック（bb0 など）と、その間の移動が見える。"),
            "ruby" => (["--dump=insns", file], "YARV 命令列（ruby --dump=insns）", "YARV 仮想機械の命令。putobject で値を積み、send でメソッドを呼ぶ。"),
            _ => (["-d", "opcache.enable_cli=1", "-d", "opcache.opt_debug_level=0x10000", file], "opcode（OPcache の最適化前）", "Zend VM が実行する命令（ECHO・ADD・ASSIGN など）。"),
        };

        var watch = Stopwatch.StartNew();
        var output = await ProcessRunner.RunAsync(tool.Path!, args, dir, GeneratorUtil.CompileTimeout, cancellationToken).ConfigureAwait(false);
        result.IsReal = true;
        result.ToolName = ToolName;
        result.ToolVersion = tool.Version;
        result.CommandLine = ToolName + " " + string.Join(' ', args);
        result.ElapsedMs = watch.ElapsedMilliseconds;
        result.Note = "この言語は生成物をそのまま表示します（ソースの行との対応づけは行いません）。";

        var text = _langCode == "rust" && File.Exists(Path.Combine(dir, "main.mir"))
            ? await File.ReadAllTextAsync(Path.Combine(dir, "main.mir"), cancellationToken).ConfigureAwait(false)
            : output.Combined;
        var artifact = new GeneratedArtifact { Title = title, Kind = "Raw", Description = description };
        foreach (var line in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n').Take(4000))
        {
            artifact.Lines.Add(new GenLine(line));
        }

        result.Artifacts.Add(artifact);
        result.Success = output.ExitCode == 0 || (_langCode == "php" && output.StdOut.Length > 0);
        if (!result.Success)
        {
            result.Diagnostics.Add(new Diagnostic("error", "", GeneratorUtil.Clip(output.Combined, 2000), 1, 1));
            return result;
        }

        if (options.RunProgram)
        {
            var (runFile, runArgs) = _langCode switch
            {
                "go" or "rust" => (Path.Combine(dir, "main.exe"), Array.Empty<string>()),
                _ => (tool.Path!, new[] { file }),
            };
            if (File.Exists(runFile))
            {
                var run = await ProcessRunner.RunAsync(runFile, runArgs, dir, GeneratorUtil.RunTimeout, cancellationToken).ConfigureAwait(false);
                result.RunOutput = GeneratorUtil.Clip(run.Combined);
                result.RunExitCode = run.ExitCode;
                result.RunElapsedMs = run.ElapsedMs;
            }
        }

        return result;
    }
}
