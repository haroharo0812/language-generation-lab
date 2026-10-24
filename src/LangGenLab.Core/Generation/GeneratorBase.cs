using System.Reflection;
using System.Text.RegularExpressions;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Generation;

/// <summary>生成のしかた（最適化するか、作ったプログラムを実行するか）。</summary>
public sealed record GenerationOptions(bool Optimize = false, bool RunProgram = true)
{
    public string Key => (Optimize ? "O" : "D") + (RunProgram ? "R" : "N");
}

/// <summary>言語 1 つ分の「本物の生成」。</summary>
public interface ILanguageGenerator
{
    /// <summary>キャッシュの鍵に入れる、使うツールの名前と版。ツールが無ければ null。</summary>
    Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken);

    Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken);
}

internal static partial class GeneratorUtil
{
    public static readonly TimeSpan CompileTimeout = TimeSpan.FromSeconds(90);
    public static readonly TimeSpan RunTimeout = TimeSpan.FromSeconds(20);

    /// <summary>埋め込みの補助スクリプト（Generation/Helpers）を読む。</summary>
    public static string Helper(string fileName)
    {
        var assembly = Assembly.GetExecutingAssembly();
        var name = assembly.GetManifestResourceNames().FirstOrDefault(n => n.EndsWith("Helpers." + fileName, StringComparison.Ordinal))
            ?? throw new InvalidOperationException("補助スクリプトが見つかりません: " + fileName);
        using var stream = assembly.GetManifestResourceStream(name)!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>作業フォルダーの前回の中身を消して、空にする。</summary>
    public static void ResetDirectory(string directory)
    {
        if (Directory.Exists(directory))
        {
            foreach (var file in Directory.GetFiles(directory, "*", SearchOption.AllDirectories))
            {
                try
                {
                    File.Delete(file);
                }
                catch (IOException)
                {
                    // 実行中のプログラムが掴んでいるファイルは次回に消す
                }
                catch (UnauthorizedAccessException)
                {
                }
            }
        }

        Directory.CreateDirectory(directory);
    }

    /// <summary>「file(3,5): error XX0001: message」形式の診断を読む（C# 以外のコンパイラーも同じ形式が多い）。</summary>
    public static List<Diagnostic> ParseMsBuildStyle(string output, string? onlyFile = null)
    {
        var list = new List<Diagnostic>();
        foreach (Match m in MsBuildDiagRegex().Matches(output))
        {
            // 標準ライブラリの型定義など、レッスンのファイル以外の診断は出さない
            if (onlyFile is not null && !m.Groups["file"].Value.Trim().EndsWith(onlyFile, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            list.Add(new Diagnostic(m.Groups["sev"].Value.ToLowerInvariant(), m.Groups["code"].Value, m.Groups["msg"].Value.Trim(),
                int.Parse(m.Groups["line"].Value, System.Globalization.CultureInfo.InvariantCulture),
                int.Parse(m.Groups["col"].Value, System.Globalization.CultureInfo.InvariantCulture)));
        }

        return list;
    }

    /// <summary>実行結果の表示が長くなりすぎないように切る。</summary>
    public static string Clip(string text, int max = 20000) => text.Length <= max ? text : text[..max] + "\n…（長いので省略しました）";

    [GeneratedRegex(@"^(?<file>[^\r\n(]*)\((?<line>\d+),(?<col>\d+)\)\s*:\s*(?<sev>error|warning)\s+(?<code>[A-Z]+\d+)\s*:\s*(?<msg>[^\r\n]*)", RegexOptions.Multiline | RegexOptions.IgnoreCase)]
    private static partial Regex MsBuildDiagRegex();
}
