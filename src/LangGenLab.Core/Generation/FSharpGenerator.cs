using System.Diagnostics;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Generation;

/// <summary>
/// F# を、.NET SDK に入っている公式の F# コンパイラー（fsc.dll）で本当にコンパイルする。
/// できた .dll と PDB から IL を読み、FSharp.Core と一緒に実行する。
/// </summary>
public sealed class FSharpGenerator : ILanguageGenerator
{
    private readonly ToolLocator _tools;

    public FSharpGenerator(ToolLocator tools)
    {
        _tools = tools;
    }

    public async Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken)
    {
        var fsc = await _tools.GetAsync("fsc", cancellationToken).ConfigureAwait(false);
        return fsc.Found ? ("fsc", fsc.Version) : null;
    }

    public async Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken)
    {
        var result = new GenerationResult { LangCode = "fsharp" };
        var dotnet = await _tools.GetAsync("dotnet", cancellationToken).ConfigureAwait(false);
        var fsc = await _tools.GetAsync("fsc", cancellationToken).ConfigureAwait(false);
        if (!dotnet.Found || !fsc.Found)
        {
            result.Note = "F# コンパイラー（.NET SDK の FSharp\\fsc.dll）が見つかりません。.NET SDK を入れると本物を生成できます。";
            return result;
        }

        var dotnetRoot = Path.GetDirectoryName(dotnet.Path!)!;
        var refs = ToolLocator.FindReferenceAssemblies(dotnetRoot);
        if (refs is null)
        {
            result.Note = ".NET の参照アセンブリ（packs\\Microsoft.NETCore.App.Ref）が見つかりません。";
            return result;
        }

        var fsharpCore = Path.Combine(Path.GetDirectoryName(fsc.Path!)!, "FSharp.Core.dll");
        var dir = _tools.WorkDirectory("fsharp");
        GeneratorUtil.ResetDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "Program.fs"), code, new System.Text.UTF8Encoding(true), cancellationToken).ConfigureAwait(false);

        // 引数が多い（参照が 160 個以上）ので、応答ファイル（.rsp）で渡す。空白を含むパスでも 1 行 1 引数ならそのまま通る
        var rsp = new List<string>
        {
            "--nologo", "--noframework", "--targetprofile:netcore", "--target:exe", "--debug:portable",
            options.Optimize ? "--optimize+" : "--optimize-",
            "-r:" + fsharpCore,
        };
        rsp.AddRange(Directory.GetFiles(refs, "*.dll").Select(f => "-r:" + f));
        rsp.Add("-o:Program.dll");
        rsp.Add("Program.fs");
        await File.WriteAllLinesAsync(Path.Combine(dir, "args.rsp"), rsp, cancellationToken).ConfigureAwait(false);

        var watch = Stopwatch.StartNew();
        var compile = await ProcessRunner.RunAsync(dotnet.Path!, [fsc.Path!, "@args.rsp"], dir, GeneratorUtil.CompileTimeout, cancellationToken,
            new Dictionary<string, string> { ["DOTNET_CLI_UI_LANGUAGE"] = "ja" }).ConfigureAwait(false);
        result.IsReal = true;
        result.ToolName = "F# コンパイラー（fsc.dll）";
        result.ToolVersion = fsc.Version;
        result.CommandLine = $"dotnet fsc.dll --targetprofile:netcore --target:exe --debug:portable {(options.Optimize ? "--optimize+" : "--optimize-")} -r:FSharp.Core.dll -r:（参照アセンブリ {rsp.Count - 9} 個） -o:Program.dll Program.fs";
        result.Diagnostics.AddRange(GeneratorUtil.ParseMsBuildStyle(compile.Combined));
        var dll = Path.Combine(dir, "Program.dll");
        result.Success = compile.ExitCode == 0 && File.Exists(dll);
        if (!result.Success && result.Diagnostics.Count == 0)
        {
            result.Diagnostics.Add(new Diagnostic("error", "", GeneratorUtil.Clip(compile.Combined, 2000), 1, 1));
        }

        if (result.Success)
        {
            var image = await File.ReadAllBytesAsync(dll, cancellationToken).ConfigureAwait(false);
            var pdbPath = Path.Combine(dir, "Program.pdb");
            var pdb = File.Exists(pdbPath) ? await File.ReadAllBytesAsync(pdbPath, cancellationToken).ConfigureAwait(false) : null;
            var disassembly = IlDisassembler.Disassemble(image, pdb);
            result.Artifacts.Add(disassembly.Il);
            result.Artifacts.Add(disassembly.Metadata);
            result.SemanticFacts.Add($"生成したアセンブリ: 型 {disassembly.TypeCount} 個・本体のあるメソッド {disassembly.MethodCount} 個（{(options.Optimize ? "最適化あり" : "最適化なし")}）");
            result.SemanticFacts.Add("F# のモジュールは static クラス、let で定義した関数は static メソッドになる（メタデータを参照）。");
        }

        result.ElapsedMs = watch.ElapsedMilliseconds;

        if (result.Success && options.RunProgram)
        {
            File.Copy(fsharpCore, Path.Combine(dir, "FSharp.Core.dll"), overwrite: true);
            await File.WriteAllTextAsync(Path.Combine(dir, "Program.runtimeconfig.json"), RoslynGenerator.RuntimeConfig(), cancellationToken).ConfigureAwait(false);
            var run = await ProcessRunner.RunAsync(dotnet.Path!, ["exec", "Program.dll"], dir, GeneratorUtil.RunTimeout, cancellationToken).ConfigureAwait(false);
            result.RunOutput = GeneratorUtil.Clip(run.TimedOut ? run.Combined + "\n（時間切れのため止めました）" : run.Combined);
            result.RunExitCode = run.ExitCode;
            result.RunElapsedMs = run.ElapsedMs;
        }

        return result;
    }
}
