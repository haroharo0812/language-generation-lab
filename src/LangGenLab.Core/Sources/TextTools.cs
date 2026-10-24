using System.Net;
using System.Text.RegularExpressions;

namespace LangGenLab.Core.Sources;

/// <summary>公式ページ（HTML・Markdown・XML）から文字を取り出すための小道具。</summary>
public static partial class TextTools
{
    /// <summary>HTML のタグを外して実体参照を戻し、空白を 1 つにまとめる。</summary>
    public static string StripTags(string html)
    {
        var noScript = ScriptRegex().Replace(html, " ");
        var text = TagRegex().Replace(noScript, " ");
        text = WebUtility.HtmlDecode(text);
        return SpaceRegex().Replace(text, " ").Trim();
    }

    /// <summary>HTML のタグを外す。改行は残す（&lt;pre&gt; の中身を行ごとに読むため）。</summary>
    public static string StripTagsKeepLines(string html)
    {
        var text = TagRegex().Replace(html, "");
        return WebUtility.HtmlDecode(text);
    }

    /// <summary>Markdown のインライン記法（リンク・コード・強調）を外して読める文にする。</summary>
    public static string MarkdownToPlain(string markdown)
    {
        var text = MdLinkRegex().Replace(markdown, "$1");
        text = text.Replace("`", "", StringComparison.Ordinal)
            .Replace("**", "", StringComparison.Ordinal);
        text = XrefRegex().Replace(text, m => m.Groups[1].Value.Split('.').Last());
        text = WebUtility.HtmlDecode(TagRegex().Replace(text, ""));
        return SpaceRegex().Replace(text, " ").Trim();
    }

    /// <summary>
    /// learn.microsoft.com の原典（dotnet/docs の Markdown）にある相対リンクを、公開ページの URL に直す。
    /// 例: 基準 https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/ と ../operators/x.md#y
    /// → https://learn.microsoft.com/dotnet/csharp/language-reference/operators/x#y
    /// </summary>
    public static string ResolveDocsLink(string baseDirectoryUrl, string relative)
    {
        if (string.IsNullOrWhiteSpace(relative))
        {
            return "";
        }

        if (relative.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            return relative;
        }

        var baseUri = new Uri(baseDirectoryUrl.EndsWith('/') ? baseDirectoryUrl : baseDirectoryUrl + "/");
        var resolved = new Uri(baseUri, relative).ToString();
        var hash = resolved.IndexOf('#', StringComparison.Ordinal);
        var path = hash >= 0 ? resolved[..hash] : resolved;
        var anchor = hash >= 0 ? resolved[hash..] : "";
        if (path.EndsWith(".md", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^3];
        }

        if (path.EndsWith("/index", StringComparison.OrdinalIgnoreCase))
        {
            path = path[..^5];
        }

        return path + anchor;
    }

    /// <summary>「Oct 21 2026」「21 Oct 2026」「2026-10-21」「2026/10/21」などを日付にする。読めなければ null。</summary>
    public static DateTime? ParseLooseDate(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var formats = new[]
        {
            "yyyy-MM-dd", "yyyy/MM/dd", "yyyy-MM", "dd MMM yyyy", "d MMM yyyy", "MMM dd yyyy", "MMM d yyyy", "MMMM d, yyyy", "MMMM dd, yyyy",
            "yyyy-MM-ddTHH:mm:ssZ", "yyyy-MM-ddTHH:mm:ss.fffZ",
        };
        var trimmed = text.Trim();
        if (DateTime.TryParseExact(trimmed, formats, System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out var date))
        {
            return date.Date;
        }

        return null;
    }

    public static string DateText(DateTime? date) => date?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) ?? "";

    [GeneratedRegex(@"<(script|style)\b[^>]*>.*?</\1>", RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex ScriptRegex();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex SpaceRegex();

    [GeneratedRegex(@"\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex MdLinkRegex();

    [GeneratedRegex(@"<xref:([^?>]+)[^>]*>")]
    private static partial Regex XrefRegex();
}
