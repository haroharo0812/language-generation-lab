using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Generation;

/// <summary>
/// 補助スクリプト（goast.go・rbhelper.rb・phphelper.php）が書き出す共通の JSON
/// （version・tokens・ast・symbols・error）を、生成の結果に写す。
/// </summary>
internal static class HelperJson
{
    public static void Apply(string json, GenerationResult result, Func<string, string, TokenKind> kindOf, string tokenSource, string treeSource)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        if (root.TryGetProperty("error", out var error) && error.ValueKind == JsonValueKind.Object)
        {
            result.Diagnostics.Add(new Diagnostic("error", "", error.GetProperty("msg").GetString() ?? "", error.GetProperty("line").GetInt32(), 1));
        }

        var tokens = new List<Token>();
        foreach (var t in root.GetProperty("tokens").EnumerateArray())
        {
            var type = t[0].GetString() ?? "";
            var text = t[1].GetString() ?? "";
            tokens.Add(new Token(kindOf(type, text), text, t[2].GetInt32(), t[3].GetInt32(), 0));
        }

        result.CompilerTokens = tokens;
        result.CompilerTokenSource = tokenSource;
        if (root.TryGetProperty("ast", out var ast) && ast.ValueKind == JsonValueKind.Object)
        {
            result.Tree = PythonGenerator.ToTree(ast);
            result.TreeSource = treeSource;
        }

        foreach (var fact in root.GetProperty("symbols").EnumerateArray())
        {
            result.SemanticFacts.Add(fact.GetString() ?? "");
        }
    }

    /// <summary>補助スクリプトが失敗しても生成物は見せたいので、読めなければ何もしない。</summary>
    public static void TryApply(ProcessResult run, GenerationResult result, Func<string, string, TokenKind> kindOf, string tokenSource, string treeSource)
    {
        if (run.ExitCode != 0 || run.StdOut.Trim().Length == 0)
        {
            return;
        }

        try
        {
            Apply(run.StdOut.Trim().Split('\n')[^1], result, kindOf, tokenSource, treeSource);
        }
        catch (JsonException)
        {
        }
        catch (KeyNotFoundException)
        {
        }
    }
}

/// <summary>
/// Go を公式の go コマンドで生成する。字句・構文木・型は Go 自身の go/scanner・go/ast・go/types（補助プログラム goast）、
/// 生成物は go build -gcflags=-S のアセンブリと -m の最適化の判断（インライン化・エスケープ解析）。
/// </summary>
public sealed partial class GoGenerator : ILanguageGenerator
{
    private readonly ToolLocator _tools;

    public GoGenerator(ToolLocator tools)
    {
        _tools = tools;
    }

    public async Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken)
    {
        var go = await _tools.GetAsync("go", cancellationToken).ConfigureAwait(false);
        return go.Found ? ("go", go.Version) : null;
    }

    /// <summary>このアプリの外の設定（go.work・GOFLAGS・ツールチェーンの自動切り替え）に左右されないようにする。</summary>
    public static Dictionary<string, string> Environment(string goExe) => new()
    {
        ["GOTOOLCHAIN"] = "local",
        ["CGO_ENABLED"] = "0",
        ["GOFLAGS"] = "",
        ["GOWORK"] = "off",
        ["PATH"] = Path.GetDirectoryName(goExe) + ";" + System.Environment.GetEnvironmentVariable("PATH"),
    };

    public async Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken)
    {
        var result = new GenerationResult { LangCode = "go" };
        var go = await _tools.GetAsync("go", cancellationToken).ConfigureAwait(false);
        if (!go.Found)
        {
            result.Note = "Go が見つかりません。［⑧ 実行環境］で「Go」を作成すると、本物のアセンブリと構文木を生成できます。";
            return result;
        }

        var env = Environment(go.Path!);
        var dir = _tools.WorkDirectory("go");
        GeneratorUtil.ResetDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "main.go"), code, new System.Text.UTF8Encoding(false), cancellationToken).ConfigureAwait(false);

        var watch = Stopwatch.StartNew();
        var helper = await EnsureHelperAsync(go, env, cancellationToken).ConfigureAwait(false);
        if (helper is not null)
        {
            var analysis = await ProcessRunner.RunAsync(helper, ["main.go"], dir, GeneratorUtil.CompileTimeout, cancellationToken, env).ConfigureAwait(false);
            HelperJson.TryApply(analysis, result, KindOf, "Go 本物の字句（go/scanner。改行で自動に入るセミコロン ⟨;⟩ も見える）", "Go 本物の構文木（go/ast）");
            result.Diagnostics.Clear();
        }

        var flags = options.Optimize ? "-S -m" : "-S -m -N -l";
        string[] args = ["build", "-gcflags=" + flags, "-o", "main.exe", "main.go"];
        var build = await ProcessRunner.RunAsync(go.Path!, args, dir, TimeSpan.FromMinutes(5), cancellationToken, env).ConfigureAwait(false);
        result.IsReal = true;
        result.ToolName = "go（gc コンパイラー）";
        result.ToolVersion = go.Version;
        result.CommandLine = "go build -gcflags=\"" + flags + "\" -o main.exe main.go";
        result.ElapsedMs = watch.ElapsedMilliseconds;
        result.Note = options.Optimize
            ? "最適化あり（Go の既定）。インライン化された関数は呼び出し元に溶け込みます。"
            : "最適化なし（-N）・インライン化なし（-l）で、ソースの行と命令の対応を追いやすくしています。初回は標準ライブラリの準備で数十秒かかります。";

        var (assembly, decisions, errors) = ParseBuildOutput(build.Combined);
        if (build.ExitCode != 0)
        {
            result.Diagnostics.AddRange(errors.Count > 0 ? errors : [new Diagnostic("error", "", GeneratorUtil.Clip(build.Combined, 2000), 1, 1)]);
            return result;
        }

        result.Artifacts.Add(assembly);
        if (decisions.Lines.Count > 0)
        {
            result.Artifacts.Add(decisions);
        }

        result.Success = assembly.Lines.Count > 0;
        if (result.Success && options.RunProgram && File.Exists(Path.Combine(dir, "main.exe")))
        {
            var run = await ProcessRunner.RunAsync(Path.Combine(dir, "main.exe"), [], dir, GeneratorUtil.RunTimeout, cancellationToken).ConfigureAwait(false);
            result.RunOutput = GeneratorUtil.Clip(run.TimedOut ? run.Combined + "\n（時間切れのため止めました）" : run.Combined);
            result.RunExitCode = run.ExitCode;
            result.RunElapsedMs = run.ElapsedMs;
        }

        return result;
    }

    /// <summary>補助プログラム goast を、Go の版ごとに 1 回だけ実行ファイルにする。</summary>
    private async Task<string?> EnsureHelperAsync(ToolInfo go, Dictionary<string, string> env, CancellationToken ct)
    {
        var helperDir = Path.Combine(_tools.ToolsRoot, "goast", Regex.Replace(go.Version, "[^0-9A-Za-z.]", "_"));
        var exe = Path.Combine(helperDir, "goast.exe");
        if (File.Exists(exe))
        {
            return exe;
        }

        Directory.CreateDirectory(helperDir);
        await File.WriteAllTextAsync(Path.Combine(helperDir, "goast.go"), GeneratorUtil.Helper("goast.go"), new System.Text.UTF8Encoding(false), ct).ConfigureAwait(false);
        var build = await ProcessRunner.RunAsync(go.Path!, ["build", "-o", "goast.exe", "goast.go"], helperDir, TimeSpan.FromMinutes(5), ct, env).ConfigureAwait(false);
        return build.ExitCode == 0 && File.Exists(exe) ? exe : null;
    }

    public static TokenKind KindOf(string type, string text) => type switch
    {
        "keyword" => TokenKind.Reserved,
        "IDENT" => text is "true" or "false" or "nil" or "iota" or "int" or "string" or "bool" or "byte" or "rune" or "float64" or "error" or "any" ? TokenKind.Contextual : TokenKind.Identifier,
        "INT" or "FLOAT" or "IMAG" => TokenKind.Number,
        "STRING" or "CHAR" => TokenKind.String,
        "COMMENT" => TokenKind.Comment,
        "auto-semicolon" => TokenKind.Unknown,
        _ => TokenKind.Operator,
    };

    /// <summary>
    /// go build の出力から、main パッケージの関数のアセンブリ（「0x0000 00000 (main.go:5) TEXT ...」）と、
    /// -m の判断（「./main.go:10:10: inlining call to add」）と、エラーを取り出す。
    /// 機械語の 16 進表示・再配置・GC 用の FUNCDATA/PCDATA は、読みやすさのために除く。
    /// </summary>
    public static (GeneratedArtifact Assembly, GeneratedArtifact Decisions, List<Diagnostic> Errors) ParseBuildOutput(string output)
    {
        var assembly = new GeneratedArtifact
        {
            Title = "アセンブリ（go build -gcflags=-S）",
            Kind = "Assembly",
            Description = "gc コンパイラーが SSA から作った x86-64 の命令（Go 独自のアセンブリ記法。MOVQ はソース→宛先の順）。左は関数の先頭からの位置。" +
                          "CALL runtime.* は実行時ライブラリの呼び出し（メモリ確保・GC の書き込みバリアなど）。GC 用の FUNCDATA・PCDATA と 16 進の機械語は省いています。",
        };
        var decisions = new GeneratedArtifact
        {
            Title = "最適化の判断（-gcflags=-m）",
            Kind = "Raw",
            Description = "コンパイラーが下した判断。can inline（インライン化できる）・escapes to heap（ヒープに置く＝GC の対象）・does not escape（スタックに置ける）など。",
        };
        var errors = new List<Diagnostic>();
        string? function = null;
        foreach (var raw in output.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0 || line.StartsWith('#'))
            {
                continue;
            }

            if (HeaderRegex().Match(line) is { Success: true } header)
            {
                function = header.Groups["kind"].Value == "STEXT" && header.Groups["name"].Value.StartsWith("main.", StringComparison.Ordinal) ? header.Groups["name"].Value : null;
                if (function is not null)
                {
                    if (assembly.Lines.Count > 0)
                    {
                        assembly.Lines.Add(new GenLine("", null, function));
                    }

                    assembly.Lines.Add(new GenLine("関数 " + function + "（" + header.Groups["rest"].Value.Trim() + "）", null, function));
                }

                continue;
            }

            if (InstructionRegex().Match(line) is { Success: true } ins)
            {
                if (function is null)
                {
                    continue;
                }

                var op = ins.Groups["op"].Value.Replace('\t', ' ').Trim();
                if (op.StartsWith("FUNCDATA", StringComparison.Ordinal) || op.StartsWith("PCDATA", StringComparison.Ordinal))
                {
                    continue;
                }

                var parts = op.Split(' ', 2);
                var text = $"  {ins.Groups["off"].Value}  {parts[0],-8} {(parts.Length > 1 ? parts[1].Trim() : "")}".TrimEnd();
                int? src = ins.Groups["file"].Value.EndsWith("main.go", StringComparison.OrdinalIgnoreCase) ? int.Parse(ins.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture) : null;
                assembly.Lines.Add(new GenLine(text, src, function));
                continue;
            }

            if (MessageRegex().Match(line) is { Success: true } msg)
            {
                var srcLine = int.Parse(msg.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture);
                var col = int.Parse(msg.Groups["col"].Value, System.Globalization.CultureInfo.InvariantCulture);
                decisions.Lines.Add(new GenLine($"{srcLine,3}:{col,-3} {msg.Groups["msg"].Value}", srcLine));
                errors.Add(new Diagnostic("error", "", msg.Groups["msg"].Value, srcLine, col));
            }
        }

        return (assembly, decisions, errors);
    }

    [GeneratedRegex(@"^(?<name>\S+) (?<kind>STEXT|SRODATA|SNOPTRDATA|SDATA|SBSS|SNOPTRBSS|SDWARFVAR|SDWARFFCN|SDWARFINFO|SDWARFRANGE|SDWARFLOC|SDWARFLINES|SDWARFABSFCN)\b(?<rest>.*)$")]
    private static partial Regex HeaderRegex();

    [GeneratedRegex(@"^\t0x(?<off>[0-9a-f]{4,}) \d+ \((?<file>.*?):(?<line>\d+)\)\t(?<op>.*)$")]
    private static partial Regex InstructionRegex();

    [GeneratedRegex(@"^(?:\./|\.\\)?(?<file>[^:\s]*main\.go):(?<line>\d+):(?<col>\d+): (?<msg>.*)$")]
    private static partial Regex MessageRegex();
}

/// <summary>
/// Rust を rustc で生成する。MIR（借用検査と最適化に使う中間表現）と、-g つきの LLVM IR（!DILocation でソースの行と対応づく）。
/// rustc の安定版は構文木を書き出せないので、構文の木は本アプリの構造解析で表す。
/// </summary>
public sealed partial class RustGenerator : ILanguageGenerator
{
    private readonly ToolLocator _tools;

    public RustGenerator(ToolLocator tools)
    {
        _tools = tools;
    }

    public async Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken)
    {
        var rustc = await _tools.GetAsync("rustc", cancellationToken).ConfigureAwait(false);
        return rustc.Found ? ("rustc", rustc.Version) : null;
    }

    public async Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken)
    {
        var result = new GenerationResult { LangCode = "rust" };
        var rustc = await _tools.GetAsync("rustc", cancellationToken).ConfigureAwait(false);
        if (!rustc.Found)
        {
            result.Note = "rustc が見つかりません。［⑧ 実行環境］で「Rust」を作成すると、本物の MIR と LLVM IR を生成できます。";
            return result;
        }

        var dir = _tools.WorkDirectory("rust");
        GeneratorUtil.ResetDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "main.rs"), code, new System.Text.UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        var opt = options.Optimize ? "2" : "0";
        string[] args = ["--edition=2024", "--crate-name", "main", "--error-format=short", "-C", "opt-level=" + opt, "-C", "debuginfo=1",
            "--emit=mir=main.mir,llvm-ir=main.ll,link=main.exe", "main.rs"];
        var watch = Stopwatch.StartNew();
        var build = await ProcessRunner.RunAsync(rustc.Path!, args, dir, TimeSpan.FromMinutes(5), cancellationToken).ConfigureAwait(false);
        result.IsReal = true;
        result.ToolName = "rustc";
        result.ToolVersion = rustc.Version;
        result.CommandLine = "rustc " + string.Join(' ', args);
        result.ElapsedMs = watch.ElapsedMilliseconds;
        result.Note = "MIR は借用検査のあとの中間表現、LLVM IR は機械語の一歩手前です。" + (options.Optimize ? "最適化（opt-level=2）で、関数のインライン化や定数の畳み込みが起きます。" : "最適化なし（opt-level=0）。");
        result.Diagnostics.AddRange(ParseDiagnostics(build.Combined));

        if (File.Exists(Path.Combine(dir, "main.mir")))
        {
            result.Artifacts.Add(ParseMir(await File.ReadAllTextAsync(Path.Combine(dir, "main.mir"), cancellationToken).ConfigureAwait(false)));
        }

        if (File.Exists(Path.Combine(dir, "main.ll")))
        {
            result.Artifacts.Add(ParseLlvmIr(await File.ReadAllTextAsync(Path.Combine(dir, "main.ll"), cancellationToken).ConfigureAwait(false)));
        }

        result.Success = build.ExitCode == 0 && result.Artifacts.Count > 0;
        if (build.ExitCode != 0 && result.Diagnostics.Count == 0)
        {
            result.Diagnostics.Add(new Diagnostic("error", "", GeneratorUtil.Clip(build.Combined, 2000), 1, 1));
        }

        if (result.Success && options.RunProgram && File.Exists(Path.Combine(dir, "main.exe")))
        {
            var run = await ProcessRunner.RunAsync(Path.Combine(dir, "main.exe"), [], dir, GeneratorUtil.RunTimeout, cancellationToken).ConfigureAwait(false);
            result.RunOutput = GeneratorUtil.Clip(run.TimedOut ? run.Combined + "\n（時間切れのため止めました）" : run.Combined);
            result.RunExitCode = run.ExitCode;
            result.RunElapsedMs = run.ElapsedMs;
        }

        return result;
    }

    /// <summary>「main.rs:3:5: error[E0384]: cannot assign twice ...」を読む。</summary>
    public static List<Diagnostic> ParseDiagnostics(string output) =>
        DiagnosticRegex().Matches(output).Select(m => new Diagnostic(
            m.Groups["sev"].Value, m.Groups["code"].Value, m.Groups["msg"].Value.Trim(),
            int.Parse(m.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture),
            int.Parse(m.Groups["col"].Value, System.Globalization.CultureInfo.InvariantCulture))).ToList();

    /// <summary>MIR。関数（fn）ごとにまとめ、「// at main.rs:3:9」のような位置の注記があれば、その行と対応づける。</summary>
    public static GeneratedArtifact ParseMir(string mir)
    {
        var artifact = new GeneratedArtifact
        {
            Title = "MIR（rustc --emit=mir）",
            Kind = "MIR",
            Description = "Rust の中水準の中間表現。let _1: i32 は局所変数（_0 は戻り値）、bb0 などは基本ブロック、StorageLive / StorageDead は変数の寿命、" +
                          "move / copy は所有権の移動と複製。借用検査（borrow check）はこの形で行われる。" +
                          "安定版の rustc は MIR にソースの行を付けないので、行との対応は LLVM IR（対応図）で見る。",
        };
        var group = "";
        int? current = null;
        foreach (var raw in mir.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = raw.TrimEnd();
            if (FnRegex().Match(line) is { Success: true } fn)
            {
                group = fn.Groups[1].Value;
                current = null;
            }

            if (MirSpanRegex().Match(line) is { Success: true } span)
            {
                current = int.Parse(span.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                line = MirSpanRegex().Replace(line, "").TrimEnd();
            }

            artifact.Lines.Add(new GenLine(line, line.Trim().Length == 0 || line.StartsWith("//", StringComparison.Ordinal) ? null : current, group));
        }

        return artifact;
    }

    /// <summary>
    /// LLVM IR。main.rs の関数（DISubprogram の file が main.rs）だけを取り出し、各命令の !dbg !N を
    /// !N = !DILocation(line: 5, ...) で引いて、ソースの行と対応づける。標準ライブラリの総称の具体化などは除く。
    /// </summary>
    public static GeneratedArtifact ParseLlvmIr(string ir)
    {
        var lines = ir.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var meta = new Dictionary<int, string>();
        foreach (var line in lines)
        {
            if (MetaRegex().Match(line) is { Success: true } m)
            {
                meta[int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)] = m.Groups[2].Value;
            }
        }

        string? FileOf(int id, int depth = 0)
        {
            if (depth > 20 || !meta.TryGetValue(id, out var body))
            {
                return null;
            }

            if (body.StartsWith("!DIFile(", StringComparison.Ordinal))
            {
                return FileNameRegex().Match(body) is { Success: true } f ? f.Groups[1].Value : null;
            }

            if (RefRegex("file").Match(body) is { Success: true } file)
            {
                return FileOf(int.Parse(file.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), depth + 1);
            }

            return RefRegex("scope").Match(body) is { Success: true } scope ? FileOf(int.Parse(scope.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), depth + 1) : null;
        }

        bool InMain(int id) => FileOf(id) is { } name && (name == "main.rs" || name.EndsWith("/main.rs", StringComparison.Ordinal) || name.EndsWith("\\main.rs", StringComparison.Ordinal));

        var artifact = new GeneratedArtifact
        {
            Title = "LLVM IR（rustc --emit=llvm-ir）",
            Kind = "LLVM",
            Description = "LLVM の中間表現（SSA 形式）。%1 などは一度だけ代入される仮の値、alloca はスタック上の場所、load / store は読み書き、call は呼び出し、br は分岐。" +
                          "関数名は Rust の名前修飾（_ZN… / _R…）を受けた形。main.rs の関数だけを表示しています。",
        };
        var keep = false;
        var group = "";
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (line.StartsWith("define ", StringComparison.Ordinal))
            {
                var dbg = DbgRegex().Match(line);
                keep = dbg.Success && InMain(int.Parse(dbg.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture));
                group = DefineNameRegex().Match(line) is { Success: true } name ? name.Groups[1].Value : "";
                if (keep && artifact.Lines.Count > 0)
                {
                    artifact.Lines.Add(new GenLine("", null, group));
                }
            }

            if (!keep)
            {
                continue;
            }

            int? src = null;
            if (DbgRegex().Match(line) is { Success: true } d && !line.StartsWith("define ", StringComparison.Ordinal)
                && meta.TryGetValue(int.Parse(d.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture), out var loc)
                && loc.StartsWith("!DILocation(", StringComparison.Ordinal) && LineRegex().Match(loc) is { Success: true } l)
            {
                src = int.Parse(l.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            }

            artifact.Lines.Add(new GenLine(DbgRegex().Replace(line, ""), src, group));
            if (line == "}")
            {
                keep = false;
            }
        }

        return artifact;
    }

    private static Regex RefRegex(string name) => name == "file" ? FileRefRegex() : ScopeRefRegex();

    [GeneratedRegex(@"^(?<file>[^:\r\n]*main\.rs):(?<line>\d+):(?<col>\d+): (?<sev>error|warning)(?:\[(?<code>\w+)\])?: (?<msg>[^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex DiagnosticRegex();

    [GeneratedRegex(@"^fn (\S+?)\(")]
    private static partial Regex FnRegex();

    [GeneratedRegex(@"\s*// (?:scope \d+ )?at (?:[^\s:]*[\\/])?main\.rs:(\d+):\d+(?:: \d+:\d+)?")]
    private static partial Regex MirSpanRegex();

    [GeneratedRegex(@"^!(\d+) = (?:distinct )?(.*)$")]
    private static partial Regex MetaRegex();

    [GeneratedRegex(@"filename: ""([^""]*)""")]
    private static partial Regex FileNameRegex();

    [GeneratedRegex(@"\bfile: !(\d+)")]
    private static partial Regex FileRefRegex();

    [GeneratedRegex(@"\bscope: !(\d+)")]
    private static partial Regex ScopeRefRegex();

    [GeneratedRegex(@",? !dbg !(\d+)")]
    private static partial Regex DbgRegex();

    [GeneratedRegex(@"\bline: (\d+)")]
    private static partial Regex LineRegex();

    [GeneratedRegex(@"@(""[^""]+""|[\w.$]+)\(")]
    private static partial Regex DefineNameRegex();
}

/// <summary>
/// Ruby を公式の ruby で生成する。字句・構文木は Ruby 標準の Prism（補助スクリプト rbhelper.rb）、
/// 生成物は YARV（Ruby の仮想機械）の命令列（ruby --dump=insns）。
/// </summary>
public sealed partial class RubyGenerator : ILanguageGenerator
{
    private readonly ToolLocator _tools;

    public RubyGenerator(ToolLocator tools)
    {
        _tools = tools;
    }

    public async Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken)
    {
        var ruby = await _tools.GetAsync("ruby", cancellationToken).ConfigureAwait(false);
        return ruby.Found ? ("ruby", ruby.Version) : null;
    }

    public async Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken)
    {
        var result = new GenerationResult { LangCode = "ruby" };
        var ruby = await _tools.GetAsync("ruby", cancellationToken).ConfigureAwait(false);
        if (!ruby.Found)
        {
            result.Note = "Ruby が見つかりません。［⑧ 実行環境］で「Ruby」を作成すると、本物の YARV 命令列と構文木を生成できます。";
            return result;
        }

        var dir = _tools.WorkDirectory("ruby");
        GeneratorUtil.ResetDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "main.rb"), code, new System.Text.UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(dir, "rbhelper.rb"), GeneratorUtil.Helper("rbhelper.rb"), new System.Text.UTF8Encoding(false), cancellationToken).ConfigureAwait(false);

        var watch = Stopwatch.StartNew();
        var analysis = await ProcessRunner.RunAsync(ruby.Path!, ["-E", "UTF-8:UTF-8", "rbhelper.rb", "main.rb"], dir, GeneratorUtil.CompileTimeout, cancellationToken).ConfigureAwait(false);
        HelperJson.TryApply(analysis, result, KindOf, "Ruby 本物の字句（Prism.lex）", "Ruby 本物の構文木（Prism.parse。Ruby 3.4 からの標準の構文解析器）");

        string[] args = ["-E", "UTF-8:UTF-8", "--dump=insns", "main.rb"];
        var dump = await ProcessRunner.RunAsync(ruby.Path!, args, dir, GeneratorUtil.CompileTimeout, cancellationToken).ConfigureAwait(false);
        result.IsReal = true;
        result.ToolName = "ruby（YARV）";
        result.ToolVersion = ruby.Version;
        result.CommandLine = "ruby --dump=insns main.rb";
        result.ElapsedMs = watch.ElapsedMilliseconds;
        result.Note = "Ruby は実行の直前に、ソースを YARV の命令列（バイトコード）にコンパイルします。--dump=insns はその命令列を表示するだけで、プログラムは実行しません。";
        if (dump.ExitCode != 0)
        {
            if (!result.HasErrors)
            {
                result.Diagnostics.Add(new Diagnostic("error", "", GeneratorUtil.Clip(dump.Combined, 2000), ErrorLine(dump.Combined), 1));
            }

            return result;
        }

        result.Artifacts.Add(ParseInsns(dump.StdOut));
        result.Success = !result.HasErrors;
        if (result.Success && options.RunProgram)
        {
            var run = await ProcessRunner.RunAsync(ruby.Path!, ["-E", "UTF-8:UTF-8", "main.rb"], dir, GeneratorUtil.RunTimeout, cancellationToken).ConfigureAwait(false);
            result.RunOutput = GeneratorUtil.Clip(run.TimedOut ? run.Combined + "\n（時間切れのため止めました）" : run.Combined);
            result.RunExitCode = run.ExitCode;
            result.RunElapsedMs = run.ElapsedMs;
        }

        return result;
    }

    private static int ErrorLine(string output) => LineRefRegex().Match(output) is { Success: true } m ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 1;

    public static TokenKind KindOf(string type, string text) => type switch
    {
        _ when type.StartsWith("KEYWORD_", StringComparison.Ordinal) => TokenKind.Reserved,
        "IDENTIFIER" or "CONSTANT" or "METHOD_NAME" or "INSTANCE_VARIABLE" or "GLOBAL_VARIABLE" or "CLASS_VARIABLE" or "LABEL" => TokenKind.Identifier,
        "INTEGER" or "FLOAT" or "RATIONAL_NUMBER" or "IMAGINARY_NUMBER" => TokenKind.Number,
        _ when type.StartsWith("STRING", StringComparison.Ordinal) || type.StartsWith("HEREDOC", StringComparison.Ordinal) || type is "SYMBOL_BEGIN" or "CHARACTER_LITERAL" => TokenKind.String,
        "COMMENT" or "EMBDOC_BEGIN" or "EMBDOC_LINE" or "EMBDOC_END" => TokenKind.Comment,
        "NEWLINE" or "IGNORED_NEWLINE" => TokenKind.NewLine,
        _ => TokenKind.Operator,
    };

    /// <summary>
    /// 「0003 opt_plus  &lt;calldata!mid:+, argc:1, ARGS_SIMPLE&gt;[CcCr]   (   2)[Li]」の (   2) はソースの行。
    /// 行が変わったところにだけ付くので、付いていない命令は直前の行を引き継ぐ。
    /// </summary>
    public static GeneratedArtifact ParseInsns(string dump)
    {
        var artifact = new GeneratedArtifact
        {
            Title = "YARV 命令列（ruby --dump=insns）",
            Kind = "Bytecode",
            Description = "YARV（Ruby の仮想機械）の命令。スタックに値を積んで計算する。putobject / putself は値を積む、getlocal / setlocal は局所変数、" +
                          "opt_plus などは特別に速くした演算、opt_send_without_block / send はメソッド呼び出し、leave は戻る。メソッドやブロックごとに別の命令列（ISeq）になる。",
        };
        var group = "";
        int? current = null;
        foreach (var raw in dump.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.StartsWith("== disasm:", StringComparison.Ordinal))
            {
                group = IseqRegex().Match(line) is { Success: true } iseq ? iseq.Groups[1].Value : line;
                current = null;
                if (artifact.Lines.Count > 0)
                {
                    artifact.Lines.Add(new GenLine("", null, group));
                }

                artifact.Lines.Add(new GenLine("命令列 " + group, null, group));
                continue;
            }

            if (InsnRegex().Match(line) is { Success: true } insn)
            {
                if (insn.Groups["line"].Success)
                {
                    current = int.Parse(insn.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture);
                }

                artifact.Lines.Add(new GenLine("  " + insn.Groups["body"].Value.TrimEnd(), current, group));
                continue;
            }

            if (line.Length > 0)
            {
                artifact.Lines.Add(new GenLine("  " + line, null, group));
            }
        }

        return artifact;
    }

    [GeneratedRegex(@"#<ISeq:(.+?)@[^@]*main\.rb")]
    private static partial Regex IseqRegex();

    [GeneratedRegex(@"^(?<body>\d{4} .*?)\s*(?:\(\s*(?<line>\d+)\))?(?:\[[A-Za-z]+\])?\s*$")]
    private static partial Regex InsnRegex();

    [GeneratedRegex(@"main\.rb:(\d+)")]
    private static partial Regex LineRefRegex();
}

/// <summary>
/// PHP を公式の php で生成する。字句は PhpToken::tokenize（補助スクリプト phphelper.php）、
/// 生成物は Zend VM の opcode（PHP に同梱の phpdbg -p*。各命令にソースの行 L が付く）。
/// </summary>
public sealed partial class PhpGenerator : ILanguageGenerator
{
    private readonly ToolLocator _tools;

    public PhpGenerator(ToolLocator tools)
    {
        _tools = tools;
    }

    public async Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken)
    {
        var php = await _tools.GetAsync("php", cancellationToken).ConfigureAwait(false);
        return php.Found ? ("php", php.Version) : null;
    }

    public async Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken)
    {
        var result = new GenerationResult { LangCode = "php" };
        var php = await _tools.GetAsync("php", cancellationToken).ConfigureAwait(false);
        if (!php.Found)
        {
            result.Note = "PHP が見つかりません。［⑧ 実行環境］で「PHP」を作成すると、本物の opcode を生成できます。";
            return result;
        }

        var dir = _tools.WorkDirectory("php");
        GeneratorUtil.ResetDirectory(dir);
        await File.WriteAllTextAsync(Path.Combine(dir, "main.php"), code, new System.Text.UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
        await File.WriteAllTextAsync(Path.Combine(dir, "phphelper.php"), GeneratorUtil.Helper("phphelper.php"), new System.Text.UTF8Encoding(false), cancellationToken).ConfigureAwait(false);

        var watch = Stopwatch.StartNew();
        var analysis = await ProcessRunner.RunAsync(php.Path!, ["-n", "phphelper.php", "main.php"], dir, GeneratorUtil.CompileTimeout, cancellationToken).ConfigureAwait(false);
        HelperJson.TryApply(analysis, result, KindOf, "PHP 本物の字句（PhpToken::tokenize）", "");

        var phpdbg = Path.Combine(Path.GetDirectoryName(php.Path!)!, "phpdbg.exe");
        result.IsReal = true;
        result.ToolName = "php（Zend Engine）";
        result.ToolVersion = php.Version;
        result.Note = "PHP は実行のたびにソースを Zend VM の opcode にコンパイルします（OPcache はそれを覚えて使い回す仕組み）。構文の木は本アプリの構造解析で表します。";
        if (!File.Exists(phpdbg))
        {
            result.Note += " phpdbg.exe が無いため opcode を表示できません。";
            result.ElapsedMs = watch.ElapsedMilliseconds;
            return result;
        }

        var lint = await ProcessRunner.RunAsync(php.Path!, ["-n", "-l", "main.php"], dir, GeneratorUtil.CompileTimeout, cancellationToken).ConfigureAwait(false);
        if (lint.ExitCode != 0)
        {
            if (!result.HasErrors)
            {
                result.Diagnostics.Add(new Diagnostic("error", "", GeneratorUtil.Clip(lint.Combined, 2000), LineRefRegex().Match(lint.Combined) is { Success: true } m ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 1, 1));
            }

            result.ElapsedMs = watch.ElapsedMilliseconds;
            return result;
        }

        var dump = await ProcessRunner.RunAsync(phpdbg, ["-n", "-p*", "main.php"], dir, GeneratorUtil.CompileTimeout, cancellationToken).ConfigureAwait(false);
        result.CommandLine = "phpdbg -n -p* main.php（コンパイルした opcode を表示するだけで、実行はしない）";
        result.ElapsedMs = watch.ElapsedMilliseconds;
        result.Artifacts.Add(ParseOpcodes(dump.Combined));
        result.Success = result.Artifacts[0].Lines.Count > 0 && !result.HasErrors;
        if (result.Success && options.RunProgram)
        {
            var run = await ProcessRunner.RunAsync(php.Path!, ["-n", "main.php"], dir, GeneratorUtil.RunTimeout, cancellationToken).ConfigureAwait(false);
            result.RunOutput = GeneratorUtil.Clip(run.TimedOut ? run.Combined + "\n（時間切れのため止めました）" : run.Combined);
            result.RunExitCode = run.ExitCode;
            result.RunElapsedMs = run.ElapsedMs;
        }

        return result;
    }

    public static TokenKind KindOf(string type, string text) => type switch
    {
        "T_VARIABLE" or "T_STRING" or "T_NAME_QUALIFIED" or "T_NAME_FULLY_QUALIFIED" or "T_NAME_RELATIVE" => TokenKind.Identifier,
        "T_LNUMBER" or "T_DNUMBER" => TokenKind.Number,
        "T_CONSTANT_ENCAPSED_STRING" or "T_ENCAPSED_AND_WHITESPACE" or "T_START_HEREDOC" or "T_END_HEREDOC" or "\"" => TokenKind.String,
        "T_COMMENT" or "T_DOC_COMMENT" => TokenKind.Comment,
        "T_WHITESPACE" => text.Contains('\n', StringComparison.Ordinal) ? TokenKind.NewLine : TokenKind.Whitespace,
        "T_OPEN_TAG" or "T_CLOSE_TAG" or "T_INLINE_HTML" => TokenKind.Unknown,
        _ when type.StartsWith("T_", StringComparison.Ordinal) && text.Length > 0 && char.IsLetter(text[0]) => TokenKind.Reserved,
        _ => TokenKind.Operator,
    };

    /// <summary>
    /// phpdbg -p* の出力。「$_main:」「add:」が関数の始まり、「L0004 0002 T2 = ADD CV0($a) CV1($b)」の L0004 がソースの行。
    /// CV は変数（compiled variable）、T / V は一時的な値。
    /// </summary>
    public static GeneratedArtifact ParseOpcodes(string dump)
    {
        var artifact = new GeneratedArtifact
        {
            Title = "opcode（Zend VM の命令）",
            Kind = "Bytecode",
            Description = "Zend VM が 1 つずつ実行する命令。CV0($x) は変数（compiled variable）、T1 / V2 は一時的な値。ASSIGN は代入、ADD は足し算、" +
                          "INIT_FCALL → SEND_VAL / SEND_VAR → DO_FCALL が関数の呼び出し、ECHO は出力、RETURN は戻る。関数ごとに別の命令の並び（op_array）になる。",
        };
        var group = "";
        foreach (var raw in dump.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0 || line.StartsWith("[Script", StringComparison.Ordinal))
            {
                continue;
            }

            if (FunctionRegex().Match(line) is { Success: true } fn)
            {
                group = WorkPathRegex().Replace(fn.Groups[1].Value, "main.php");
                if (artifact.Lines.Count > 0)
                {
                    artifact.Lines.Add(new GenLine("", null, group));
                }

                artifact.Lines.Add(new GenLine("関数 " + group, null, group));
                continue;
            }

            if (OpRegex().Match(line) is { Success: true } op)
            {
                artifact.Lines.Add(new GenLine("  " + op.Groups["num"].Value + "  " + DecodeByteEscapes(op.Groups["body"].Value), int.Parse(op.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture), group));
                continue;
            }

            // 「; (lines=8, args=0, vars=1, tmps=2)」は命令の数・引数・変数・一時値の数。ファイルの場所の行は省く
            if (line.TrimStart().StartsWith(';') && !line.Contains(".php:", StringComparison.Ordinal))
            {
                artifact.Lines.Add(new GenLine("  " + line.Trim(), null, group));
            }
        }

        return artifact;
    }

    [GeneratedRegex(@"^([^\s;][^\s]*):$")]
    private static partial Regex FunctionRegex();

    [GeneratedRegex(@"[A-Za-z]:\\[^:]*\\main\.php")]
    private static partial Regex WorkPathRegex();

    [GeneratedRegex(@"(?:\\x[0-9A-F]{2})+")]
    private static partial Regex ByteEscapeRegex();

    /// <summary>phpdbg は ASCII 以外の文字を \xE3\x81\x93 のように書くので、UTF-8 として読めるものは文字に戻す。</summary>
    public static string DecodeByteEscapes(string text) => ByteEscapeRegex().Replace(text, m =>
    {
        var bytes = Convert.FromHexString(m.Value.Replace("\\x", "", StringComparison.Ordinal));
        try
        {
            return new System.Text.UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes);
        }
        catch (System.Text.DecoderFallbackException)
        {
            return m.Value;
        }
    });

    [GeneratedRegex(@"^L(?<line>\d+) (?<num>\d{4}) (?<body>.*)$")]
    private static partial Regex OpRegex();

    [GeneratedRegex(@"on line (\d+)")]
    private static partial Regex LineRefRegex();
}
