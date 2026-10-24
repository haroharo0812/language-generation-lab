using System.Diagnostics;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Generation;

/// <summary>
/// TypeScript を、公式のコンパイラー（tsc）で本当に JavaScript にする。
/// ソースマップで、出力の JavaScript の各行が .ts の何行目から来たかを対応づけ、Node.js で実行する。
/// tsc が無ければ、画面のボタンで npm から導入できる（<see cref="InstallAsync"/>）。
/// </summary>
public sealed class TypeScriptGenerator : ILanguageGenerator
{
    private readonly ToolLocator _tools;

    public TypeScriptGenerator(ToolLocator tools)
    {
        _tools = tools;
    }

    public async Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken)
    {
        var tsc = await _tools.GetAsync("tsc", cancellationToken).ConfigureAwait(false);
        return tsc.Found ? ("tsc", tsc.Version) : null;
    }

    /// <summary>このアプリ専用のフォルダーに TypeScript を npm で入れる（ほかの環境は変えない）。</summary>
    public async Task<ProcessResult> InstallAsync(string version, CancellationToken cancellationToken)
    {
        var npm = await _tools.GetAsync("npm", cancellationToken).ConfigureAwait(false);
        if (!npm.Found)
        {
            throw new InvalidOperationException("Node.js（npm）が見つかりません。TypeScript の導入には Node.js が必要です。");
        }

        Directory.CreateDirectory(_tools.TypeScriptToolDirectory);
        var result = await ProcessRunner.RunAsync(npm.Path!, ["install", "--prefix", _tools.TypeScriptToolDirectory, "typescript@" + version, "--no-audit", "--no-fund"],
            _tools.TypeScriptToolDirectory, TimeSpan.FromMinutes(5), cancellationToken).ConfigureAwait(false);
        _tools.Forget("tsc");
        return result;
    }

    public async Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken)
    {
        var result = new GenerationResult { LangCode = "typescript" };
        var tsc = await _tools.GetAsync("tsc", cancellationToken).ConfigureAwait(false);
        if (!tsc.Found)
        {
            result.Note = "TypeScript コンパイラー（tsc）がまだありません。［TypeScript を導入］を押すと、このアプリ専用のフォルダーに npm で入れます（約 30 MB）。";
            return result;
        }

        var dir = _tools.WorkDirectory("typescript");
        GeneratorUtil.ResetDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "lesson.ts"), code, new System.Text.UTF8Encoding(false), cancellationToken).ConfigureAwait(false);

        var watch = Stopwatch.StartNew();
        var compile = await ProcessRunner.RunAsync(tsc.Path!,
            // moduleDetection force: ファイルを「モジュール」として扱い、ブラウザー用の型定義のグローバル名（name・origin など）とぶつからないようにする
            ["--target", "es2022", "--module", "esnext", "--moduleDetection", "force", "--strict", "--sourceMap", "--declaration", "--pretty", "false", "--outDir", "out", "lesson.ts"],
            dir, GeneratorUtil.CompileTimeout, cancellationToken).ConfigureAwait(false);
        result.IsReal = true;
        result.ToolName = "TypeScript コンパイラー（tsc）";
        result.ToolVersion = tsc.Version;
        result.CommandLine = "tsc --target es2022 --module esnext --moduleDetection force --strict --sourceMap --declaration --outDir out lesson.ts";
        result.ElapsedMs = watch.ElapsedMilliseconds;
        result.Diagnostics.AddRange(GeneratorUtil.ParseMsBuildStyle(compile.Combined, "lesson.ts"));

        var js = Path.Combine(dir, "out", "lesson.js");
        var map = Path.Combine(dir, "out", "lesson.js.map");
        var dts = Path.Combine(dir, "out", "lesson.d.ts");
        if (!File.Exists(js))
        {
            if (result.Diagnostics.Count == 0)
            {
                result.Diagnostics.Add(new Diagnostic("error", "", GeneratorUtil.Clip(compile.Combined, 2000), 1, 1));
            }

            return result;
        }

        var lineMap = File.Exists(map) ? SourceMap.LineMap(SourceMap.Parse(await File.ReadAllTextAsync(map, cancellationToken).ConfigureAwait(false))) : [];
        var jsArtifact = new GeneratedArtifact
        {
            Title = "JavaScript（tsc の出力）",
            Kind = "JavaScript",
            Description = "型注釈・interface・型エイリアスは消え、enum のように実行時の実体が要るものは JavaScript のコードになる。左の番号はソースマップが示す .ts の行。",
        };
        var jsLines = (await File.ReadAllTextAsync(js, cancellationToken).ConfigureAwait(false)).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        for (var i = 0; i < jsLines.Length; i++)
        {
            jsArtifact.Lines.Add(new GenLine(jsLines[i], lineMap.TryGetValue(i, out var src) ? src : null, "lesson.js"));
        }

        result.Artifacts.Add(jsArtifact);
        if (File.Exists(dts))
        {
            var dtsArtifact = new GeneratedArtifact
            {
                Title = "型宣言ファイル（.d.ts）",
                Kind = "Declaration",
                Description = "ほかの TypeScript のコードがこのファイルを使うときのための「型だけ」の情報。実行には使われない。",
            };
            foreach (var line in (await File.ReadAllTextAsync(dts, cancellationToken).ConfigureAwait(false)).Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
            {
                dtsArtifact.Lines.Add(new GenLine(line));
            }

            result.Artifacts.Add(dtsArtifact);
        }

        // tsc は型の誤りがあっても既定で JavaScript を出す（noEmitOnError を付けない限り）
        result.Success = true;
        result.SemanticFacts.Add($"型検査の結果: エラー {result.Diagnostics.Count(d => d.Severity == "error")} 件（エラーがあっても既定では JavaScript を出力する）");
        result.SemanticFacts.Add($"行数: .ts {code.Split('\n').Length} 行 → .js {jsLines.Length} 行（型だけの行は消え、enum などは増える）");
        result.SemanticFacts.Add($".js の {lineMap.Count} 行に、ソースマップで .ts の行が対応づいている");
        result.SemanticFacts.Add("ファイルをモジュールとして出力したので、最後に export {}; が付く（ES モジュールとして Node.js で実行する）");

        var node = await _tools.GetAsync("node", cancellationToken).ConfigureAwait(false);
        if (options.RunProgram && node.Found)
        {
            // 出力は ES モジュールなので、Node.js にそう伝える
            await File.WriteAllTextAsync(Path.Combine(dir, "out", "package.json"), "{ \"type\": \"module\" }\n", cancellationToken).ConfigureAwait(false);
            var run = await ProcessRunner.RunAsync(node.Path!, ["out/lesson.js"], dir, GeneratorUtil.RunTimeout, cancellationToken).ConfigureAwait(false);
            result.RunOutput = GeneratorUtil.Clip(run.TimedOut ? run.Combined + "\n（時間切れのため止めました）" : run.Combined);
            result.RunExitCode = run.ExitCode;
            result.RunElapsedMs = run.ElapsedMs;
        }

        return result;
    }
}
