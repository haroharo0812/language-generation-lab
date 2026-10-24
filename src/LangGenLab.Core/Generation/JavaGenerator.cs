using System.Diagnostics;
using System.Globalization;
using System.Text.RegularExpressions;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Generation;

/// <summary>
/// Java を、JDK の javac で本当にコンパイルし、javap でバイトコード・定数プール・行番号表（LineNumberTable）を読む。
/// 構文木は javac の公開 API（com.sun.source.tree）で取り出す。
/// </summary>
public sealed partial class JavaGenerator : ILanguageGenerator
{
    private readonly ToolLocator _tools;

    public JavaGenerator(ToolLocator tools)
    {
        _tools = tools;
    }

    public async Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken)
    {
        var javac = await _tools.GetAsync("javac", cancellationToken).ConfigureAwait(false);
        return javac.Found ? ("javac", javac.Version) : null;
    }

    /// <summary>public なクラス（または record など）の名前。ファイル名をそれに合わせる必要がある（JLS 7.6）。</summary>
    public static string MainTypeName(string code)
    {
        var m = PublicTypeRegex().Match(code);
        if (m.Success)
        {
            return m.Groups[1].Value;
        }

        var any = AnyTypeRegex().Match(code);
        return any.Success ? any.Groups[1].Value : "Main";
    }

    public async Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken)
    {
        var result = new GenerationResult { LangCode = "java" };
        var javac = await _tools.GetAsync("javac", cancellationToken).ConfigureAwait(false);
        var javap = await _tools.GetAsync("javap", cancellationToken).ConfigureAwait(false);
        var java = await _tools.GetAsync("java", cancellationToken).ConfigureAwait(false);
        if (!javac.Found || !javap.Found)
        {
            result.Note = "JDK（javac・javap）が見つかりません。JDK を入れると本物のバイトコードを生成できます。";
            return result;
        }

        var dir = _tools.WorkDirectory("java");
        GeneratorUtil.ResetDirectory(dir);
        var typeName = MainTypeName(code);
        var file = typeName + ".java";
        await File.WriteAllTextAsync(Path.Combine(dir, file), code, new System.Text.UTF8Encoding(false), cancellationToken).ConfigureAwait(false);

        var watch = Stopwatch.StartNew();

        // 構文木の取り出しはコンパイルと同時に走らせる（4 コアの PC でも待ち時間を短く）
        var astTask = java.Found ? DumpAstAsync(java.Path!, javac, dir, file, cancellationToken) : Task.FromResult<TreeNode?>(null);

        var compile = await ProcessRunner.RunAsync(javac.Path!, ["-J-Duser.language=en", "-g", "-encoding", "UTF-8", "-Xlint:all", "-d", "out", file], dir,
            GeneratorUtil.CompileTimeout, cancellationToken).ConfigureAwait(false);
        result.IsReal = true;
        result.ToolName = "javac / javap（JDK）";
        result.ToolVersion = javac.Version;
        result.CommandLine = $"javac -g -encoding UTF-8 -Xlint:all -d out {file}  →  javap -v -p -c -l out\\*.class";
        result.Diagnostics.AddRange(ParseJavacDiagnostics(compile.Combined));
        var classes = Directory.Exists(Path.Combine(dir, "out")) ? Directory.GetFiles(Path.Combine(dir, "out"), "*.class", SearchOption.AllDirectories) : [];
        result.Success = compile.ExitCode == 0 && classes.Length > 0;
        if (!result.Success && result.Diagnostics.Count == 0)
        {
            result.Diagnostics.Add(new Diagnostic("error", "", GeneratorUtil.Clip(compile.Combined, 2000), 1, 1));
        }

        if (result.Success)
        {
            var args = new List<string> { "-J-Duser.language=en", "-J-Dfile.encoding=UTF-8", "-J-Dstdout.encoding=UTF-8", "-v", "-p", "-c", "-l" };
            args.AddRange(classes.Select(c => Path.GetRelativePath(dir, c)));
            var dump = await ProcessRunner.RunAsync(javap.Path!, args, dir, GeneratorUtil.CompileTimeout, cancellationToken).ConfigureAwait(false);
            var (bytecode, pool) = ParseJavap(dump.StdOut);
            result.Artifacts.Add(bytecode);
            result.Artifacts.Add(pool);
            result.SemanticFacts.Add($"できた .class ファイル: {string.Join("・", classes.Select(Path.GetFileName))}（入れ子のクラスは別の .class になる。ラムダは .class を作らず、実行時に組み立てられる）");
            var major = MajorVersionRegex().Match(dump.StdOut);
            if (major.Success)
            {
                result.SemanticFacts.Add($"クラスファイルの版（major version）: {major.Groups[1].Value}（Java SE {int.Parse(major.Groups[1].Value, CultureInfo.InvariantCulture) - 44} 用）");
            }
        }

        result.Tree = await astTask.ConfigureAwait(false);
        if (result.Tree is not null)
        {
            result.TreeSource = "コンパイラー本物の構文木（javac の com.sun.source.tree）";
        }

        result.ElapsedMs = watch.ElapsedMilliseconds;

        if (result.Success && options.RunProgram && java.Found && code.Contains("void main", StringComparison.Ordinal))
        {
            var run = await ProcessRunner.RunAsync(java.Path!, ["-Dstdout.encoding=UTF-8", "-cp", "out", typeName], dir, GeneratorUtil.RunTimeout, cancellationToken).ConfigureAwait(false);
            result.RunOutput = GeneratorUtil.Clip(run.TimedOut ? run.Combined + "\n（時間切れのため止めました）" : run.Combined);
            result.RunExitCode = run.ExitCode;
            result.RunElapsedMs = run.ElapsedMs;
        }

        return result;
    }

    /// <summary>補助プログラム JavaAstDump を（初回だけ）コンパイルして、構文木を書き出させる。</summary>
    private async Task<TreeNode?> DumpAstAsync(string java, ToolInfo javac, string dir, string file, CancellationToken ct)
    {
        try
        {
            var helperDir = Path.Combine(_tools.DataDirectory, "tools", "javaast", Regex.Replace(javac.Version, "[^0-9A-Za-z.]", "_"));
            if (!File.Exists(Path.Combine(helperDir, "JavaAstDump.class")))
            {
                Directory.CreateDirectory(helperDir);
                await File.WriteAllTextAsync(Path.Combine(helperDir, "JavaAstDump.java"), GeneratorUtil.Helper("JavaAstDump.java"), ct).ConfigureAwait(false);
                var build = await ProcessRunner.RunAsync(javac.Path!, ["-encoding", "UTF-8", "-d", ".", "JavaAstDump.java"], helperDir, GeneratorUtil.CompileTimeout, ct).ConfigureAwait(false);
                if (build.ExitCode != 0)
                {
                    return null;
                }
            }

            var run = await ProcessRunner.RunAsync(java, ["-cp", helperDir, "JavaAstDump", file], dir, GeneratorUtil.CompileTimeout, ct).ConfigureAwait(false);
            return run.ExitCode == 0 ? ParseAstDump(run.StdOut) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    public static TreeNode? ParseAstDump(string output)
    {
        TreeNode? root = null;
        var stack = new List<TreeNode>();
        foreach (var line in output.Split('\n'))
        {
            var parts = line.TrimEnd('\r').Split('\t');
            if (parts.Length < 5 || !int.TryParse(parts[0], out var depth))
            {
                continue;
            }

            _ = int.TryParse(parts[2], out var start);
            _ = int.TryParse(parts[3], out var end);
            var node = new TreeNode(parts[1], parts[4], Math.Max(start, 0), Math.Max(end, Math.Max(start, 0)));
            if (depth == 0 || root is null)
            {
                root = node;
                stack.Clear();
                stack.Add(node);
                continue;
            }

            while (stack.Count > depth)
            {
                stack.RemoveAt(stack.Count - 1);
            }

            stack[^1].Children.Add(node);
            stack.Add(node);
        }

        return root;
    }

    /// <summary>javac の「File.java:5: error: message」を読む。</summary>
    public static List<Diagnostic> ParseJavacDiagnostics(string output)
    {
        var list = new List<Diagnostic>();
        foreach (Match m in JavacDiagRegex().Matches(output))
        {
            list.Add(new Diagnostic(m.Groups["sev"].Value, "javac", m.Groups["msg"].Value.Trim(), int.Parse(m.Groups["line"].Value, CultureInfo.InvariantCulture), 1));
        }

        return list;
    }

    /// <summary>javap -v -c -l の出力から、メソッドごとのバイトコード（行番号つき）と定数プールを取り出す。</summary>
    public static (GeneratedArtifact Bytecode, GeneratedArtifact Pool) ParseJavap(string output)
    {
        var bytecode = new GeneratedArtifact
        {
            Title = "バイトコード（JVM の命令）",
            Kind = "Bytecode",
            Description = "JVM のスタックマシンの命令。iload で局所変数をスタックに積み、iadd で足し、invokevirtual / invokestatic でメソッドを呼ぶ。#数字 は定数プールの番号。左の番号はソースの行（LineNumberTable から）。",
        };
        var pool = new GeneratedArtifact
        {
            Title = "定数プール（クラスファイルの表）",
            Kind = "ConstantPool",
            Description = "クラス名・メソッド名・文字列などを番号で並べた表。バイトコードはここを番号（#7 など）で指す。",
        };

        var lines = output.Split('\n').Select(l => l.TrimEnd('\r')).ToList();
        var currentClass = "";
        string? method = null;
        var pending = new List<(int Offset, string Text)>();
        var lineTable = new List<(int Line, int Offset)>();
        var inPool = false;
        var inBody = false;
        var inLineTable = false;

        void FlushMethod()
        {
            if (method is null)
            {
                return;
            }

            var group = currentClass + "." + method;
            bytecode.Lines.Add(new GenLine(currentClass + " :: " + method, null, group));
            var ordered = lineTable.OrderBy(x => x.Offset).ToList();
            foreach (var (offset, text) in pending)
            {
                int? sourceLine = null;
                foreach (var (line, start) in ordered)
                {
                    if (start <= offset)
                    {
                        sourceLine = line;
                    }
                }

                bytecode.Lines.Add(new GenLine("  " + text, sourceLine, group));
            }

            bytecode.Lines.Add(new GenLine("", null, group));
            pending.Clear();
            lineTable.Clear();
            method = null;
        }

        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var classHeader = ClassHeaderRegex().Match(line);
            if (classHeader.Success && !line.StartsWith(' '))
            {
                FlushMethod();
                currentClass = classHeader.Groups[1].Value;
                pool.Lines.Add(new GenLine("// " + line.Trim(), null, currentClass));
                continue;
            }

            if (line.StartsWith("Constant pool:", StringComparison.Ordinal))
            {
                inPool = true;
                continue;
            }

            if (inPool)
            {
                if (line.StartsWith("{", StringComparison.Ordinal))
                {
                    inPool = false;
                    inBody = true;
                    continue;
                }

                if (line.TrimStart().StartsWith('#'))
                {
                    pool.Lines.Add(new GenLine(line.TrimEnd(), null, currentClass));
                }

                continue;
            }

            // クラスの本体の終わり。この後の BootstrapMethods などはメソッドではない
            if (line == "}")
            {
                FlushMethod();
                inBody = false;
                continue;
            }

            // メソッドの見出し: 2 文字下げで「(」を含み「;」で終わる行（例: "  public static void main(java.lang.String[]);"）
            if (inBody && line.StartsWith("  ", StringComparison.Ordinal) && !line.StartsWith("   ", StringComparison.Ordinal) && line.TrimEnd().EndsWith(';')
                && (line.Contains('(', StringComparison.Ordinal) || line.Trim() == "static {};"))
            {
                FlushMethod();
                method = line.Trim().TrimEnd(';');
                inLineTable = false;
                continue;
            }

            if (method is null)
            {
                continue;
            }

            var instruction = InstructionRegex().Match(line);
            if (instruction.Success && !inLineTable)
            {
                pending.Add((int.Parse(instruction.Groups[1].Value, CultureInfo.InvariantCulture), instruction.Groups[1].Value.PadLeft(4) + ": " + instruction.Groups[2].Value.TrimEnd()));
                continue;
            }

            if (line.Trim() == "LineNumberTable:")
            {
                inLineTable = true;
                continue;
            }

            var ln = LineNumberRegex().Match(line);
            if (inLineTable && ln.Success)
            {
                lineTable.Add((int.Parse(ln.Groups[1].Value, CultureInfo.InvariantCulture), int.Parse(ln.Groups[2].Value, CultureInfo.InvariantCulture)));
                continue;
            }

            if (inLineTable && !ln.Success && line.Trim().Length > 0)
            {
                inLineTable = false;
            }
        }

        FlushMethod();
        return (bytecode, pool);
    }

    [GeneratedRegex(@"^\s*public\s+(?:final\s+|abstract\s+|sealed\s+)*(?:class|record|interface|enum)\s+(\w+)", RegexOptions.Multiline)]
    private static partial Regex PublicTypeRegex();

    [GeneratedRegex(@"^\s*(?:final\s+|abstract\s+)*(?:class|record|interface|enum)\s+(\w+)", RegexOptions.Multiline)]
    private static partial Regex AnyTypeRegex();

    [GeneratedRegex(@"^[^\r\n:]+\.java:(?<line>\d+):\s*(?<sev>error|warning):\s*(?<msg>[^\r\n]*)", RegexOptions.Multiline)]
    private static partial Regex JavacDiagRegex();

    [GeneratedRegex(@"major version: (\d+)")]
    private static partial Regex MajorVersionRegex();

    [GeneratedRegex(@"^(?:public |final |abstract |sealed |non-sealed )*(?:class|interface|enum|record) ([\w.$]+)")]
    private static partial Regex ClassHeaderRegex();

    [GeneratedRegex(@"^\s{6,}(\d+): (.+)$")]
    private static partial Regex InstructionRegex();

    [GeneratedRegex(@"^\s+line (\d+): (\d+)")]
    private static partial Regex LineNumberRegex();
}
