using System.Text;
using LangGenLab.Core.Catalog;
using LangGenLab.Core.Generation;
using LangGenLab.Core.Models;

namespace LangGenLab.Tests;

/// <summary>
/// 本物のコンパイラー（Roslyn・fsc・javac・CPython・pwsh・tsc・go・rustc・ruby・php・Oracle の PL/SQL）で、すべてのレッスンを実際に生成・実行する。
/// ツールがこの PC に無いものは飛ばす（TypeScript は tsc を導入済みのときだけ）。
/// 環境変数 LANGGENLAB_DUMP にフォルダーを指定すると、生成物を書き出す（解説の見直し用）。
/// </summary>
public class GenerationTests
{
    private static readonly ToolLocator Tools = new();
    private static readonly GenerationService Service = new(Tools, null);

    public static TheoryData<string> RealLessons()
    {
        var data = new TheoryData<string>();
        foreach (var lesson in LessonCatalog.All.Where(l => l.LangCode is "csharp" or "vb" or "fsharp" or "java" or "python" or "powershell" or "typescript" or "go" or "rust" or "ruby" or "php" or "plsql"))
        {
            data.Add(lesson.Id);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(RealLessons))]
    public async Task LessonCompilesAndRunsWithRealToolchain(string lessonId)
    {
        var lesson = LessonCatalog.All.Single(l => l.Id == lessonId);
        if (await Service.GetToolAsync(lesson.LangCode) is null)
        {
            return;
        }

        var result = await Service.GenerateAsync(lesson.LangCode, lesson.Code, new GenerationOptions(), useCache: false, CancellationToken.None);
        Dump(lesson, result);

        Assert.True(result.IsReal, result.Note);
        Assert.False(result.HasErrors, string.Join("\n", result.Diagnostics.Select(d => $"{d.Line}: {d.Code} {d.Message}")));
        Assert.True(result.Success);
        Assert.NotEmpty(result.Artifacts);
        Assert.Contains(result.Artifacts, a => a.HasMapping);
        if (lesson.LangCode is not ("fsharp" or "typescript" or "rust" or "php"))
        {
            // F#・TypeScript 7・rustc の安定版・PHP はコンパイラーの構文木を外に出さないので、画面では本アプリの簡易構造で見せる
            Assert.NotNull(result.Tree);
        }

        Assert.Equal(0, result.RunExitCode);
        Assert.False(string.IsNullOrWhiteSpace(result.RunOutput));
        Assert.DoesNotContain("時間切れ", result.RunOutput, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CSharpSyntaxErrorIsReportedWithLine()
    {
        var result = await Service.GenerateAsync("csharp", "int x = ;\nConsole.WriteLine(x);\n", new GenerationOptions(RunProgram: false), false, CancellationToken.None);
        Assert.True(result.HasErrors);
        Assert.Contains(result.Diagnostics, d => d.Line == 1 && d.Code == "CS1525");

        // 誤りがあっても構文木は作られ、欠けたトークンが入る（エラー回復）
        Assert.NotNull(result.Tree);
        Assert.Contains("欠けている", Flatten(result.Tree!), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OptimizeChangesIl()
    {
        var code = LessonCatalog.All.Single(l => l.Id == "csharp-03-control").Code;
        var debug = await Service.GenerateAsync("csharp", code, new GenerationOptions(Optimize: false, RunProgram: false), false, CancellationToken.None);
        var release = await Service.GenerateAsync("csharp", code, new GenerationOptions(Optimize: true, RunProgram: false), false, CancellationToken.None);
        var debugNops = debug.Artifacts[0].Lines.Count(l => l.Text.Contains(": nop", StringComparison.Ordinal));
        var releaseNops = release.Artifacts[0].Lines.Count(l => l.Text.Contains(": nop", StringComparison.Ordinal));
        Assert.True(debugNops > releaseNops, $"Debug の nop {debugNops} 個 / Release {releaseNops} 個");
    }

    [Fact]
    public void CachedResultRoundTrips()
    {
        var result = new GenerationResult { LangCode = "csharp", IsReal = true, Success = true, ToolName = "x" };
        result.Tree = new TreeNode("Root", "r", 1, 3);
        result.Tree.Children.Add(new TreeNode("Child", "c", 2, 2));
        result.Artifacts.Add(new GeneratedArtifact { Title = "IL", Kind = "IL", Lines = [new GenLine("nop", 2, "g")] });
        result.Diagnostics.Add(new Diagnostic("warning", "CS0168", "m", 1, 1));
        result.CompilerTokens = [new Token(TokenKind.Reserved, "int", 1, 1, 0)];
        var restored = GenerationService.Deserialize(GenerationService.Serialize(result))!;
        Assert.Equal("Child", restored.Tree!.Children[0].Kind);
        Assert.Equal(2, restored.Artifacts[0].Lines[0].SourceLine);
        Assert.Single(restored.Diagnostics);
        Assert.Equal(TokenKind.Reserved, restored.CompilerTokens![0].Kind);
    }

    private static string Flatten(TreeNode node) => node.Label + " " + string.Join(" ", node.Children.Select(Flatten));

    private static void Dump(Lesson lesson, GenerationResult result)
    {
        var dir = Environment.GetEnvironmentVariable("LANGGENLAB_DUMP");
        if (string.IsNullOrEmpty(dir))
        {
            return;
        }

        Directory.CreateDirectory(dir);
        var sb = new StringBuilder();
        sb.AppendLine($"# {lesson.Id} {lesson.Title}");
        sb.AppendLine($"tool: {result.ToolName} {result.ToolVersion} / {result.ElapsedMs} ms / run {result.RunElapsedMs} ms");
        sb.AppendLine("## diagnostics");
        foreach (var d in result.Diagnostics)
        {
            sb.AppendLine($"{d.Severity} {d.Code} L{d.Line}: {d.Message}");
        }

        sb.AppendLine("## facts");
        foreach (var f in result.SemanticFacts)
        {
            sb.AppendLine(f);
        }

        sb.AppendLine($"## tree ({result.TreeSource}) nodes={result.Tree?.Count()}");
        foreach (var a in result.Artifacts)
        {
            sb.AppendLine($"## artifact {a.Title} ({a.Lines.Count} lines)");
            foreach (var line in a.Lines.Take(400))
            {
                sb.AppendLine($"{line.Text}    [{line.SourceLine}]");
            }
        }

        sb.AppendLine("## run");
        sb.AppendLine(result.RunOutput);
        File.WriteAllText(Path.Combine(dir, lesson.Id + ".txt"), sb.ToString());
    }
}
