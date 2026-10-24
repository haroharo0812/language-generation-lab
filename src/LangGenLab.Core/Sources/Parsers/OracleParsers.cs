using System.Text.RegularExpressions;
using LangGenLab.Core.Models;
using static LangGenLab.Core.Sources.Parsers.MicrosoftParsers;

namespace LangGenLab.Core.Sources.Parsers;

/// <summary>Oracle の言語（Java・PL/SQL）の公式ページを読む。</summary>
public static partial class OracleParsers
{
    public const string JavaSpecsIndex = "https://docs.oracle.com/javase/specs/";

    /// <summary>docs.oracle.com/javase/specs/ の一覧から、公開されている最新の JLS の版（SE 27 など）を探す。</summary>
    public static int LatestJlsVersion(string specsIndexHtml)
    {
        var versions = JlsLinkRegex().Matches(specsIndexHtml)
            .Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture))
            .ToList();
        if (versions.Count == 0)
        {
            throw new InvalidDataException("Java 仕様の一覧ページから JLS の版を見つけられません。");
        }

        return versions.Max();
    }

    public static string JlsChapter3Url(int version) => $"https://docs.oracle.com/javase/specs/jls/se{version}/html/jls-3.html";

    /// <summary>
    /// JLS 第 3 章 §3.9 Keywords。ReservedKeyword の後の語が予約語、ContextualKeyword の後の語が文脈キーワード。
    /// SE 27 からページの目印が &lt;a name&gt; から id 属性に変わったので、両方で探す。
    /// </summary>
    public static IReadOnlyList<SpecRecord> JavaKeywords(FetchedDocuments docs)
    {
        var html = docs.Body(docs.Documents.Count - 1);
        var url = docs.Url(docs.Documents.Count - 1);
        var version = JlsVersionInUrlRegex().Match(url) is { Success: true } vm ? vm.Groups[1].Value : "?";

        var start = AnchorRegex("jls-3.9").Match(html);
        if (!start.Success)
        {
            return [];
        }

        var end = AnchorRegex("jls-3.10").Match(html, start.Index + 10);
        var section = TextTools.StripTagsKeepLines(html[start.Index..(end.Success ? end.Index : Math.Min(html.Length, start.Index + 20000))]);

        var reservedAt = section.IndexOf("ReservedKeyword:", StringComparison.Ordinal);
        var contextualAt = section.IndexOf("ContextualKeyword:", reservedAt + 1, StringComparison.Ordinal);
        if (reservedAt < 0 || contextualAt < 0)
        {
            return [];
        }

        var contextualEnd = section.IndexOf("The keywords", contextualAt, StringComparison.Ordinal);
        if (contextualEnd < 0)
        {
            contextualEnd = Math.Min(section.Length, contextualAt + 2000);
        }

        var doc = JlsChapter3Url(int.TryParse(version, out var v) ? v : 0) + "#jls-3.9";
        var list = new List<SpecRecord>();
        foreach (var word in Words(section[(reservedAt + "ReservedKeyword:".Length)..contextualAt]))
        {
            list.Add(Item("java", SpecCategory.Reserved, word, $"予約キーワード（JLS SE {version} §3.9）", doc));
        }

        foreach (var word in Words(section[(contextualAt + "ContextualKeyword:".Length)..contextualEnd]))
        {
            list.Add(Item("java", SpecCategory.Contextual, word, $"文脈キーワード（JLS SE {version} §3.9）", doc));
        }

        return Distinct(list);

        static IEnumerable<string> Words(string text)
        {
            var cleaned = text.Replace("(one of)", " ", StringComparison.Ordinal).Replace("_ (underscore)", " _ ", StringComparison.Ordinal);
            foreach (var token in cleaned.Split((char[])[' ', '\n', '\r', '\t', ' '], StringSplitOptions.RemoveEmptyEntries))
            {
                if (JavaWordRegex().IsMatch(token))
                {
                    yield return token;
                }
            }
        }
    }

    /// <summary>docs.oracle.com/javase/specs/ に並ぶ「Java SE 27」などを版として読む。</summary>
    public static IReadOnlyList<SpecRecord> JavaVersions(FetchedDocuments docs)
    {
        var list = new List<SpecRecord>();
        foreach (var version in JlsLinkRegex().Matches(docs.Body(0)).Select(m => int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture)).Distinct())
        {
            list.Add(new SpecRecord
            {
                Kind = RecordKind.Version,
                LangCode = "java",
                Key = version.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Detail = $"Java SE {version}（JLS・JVMS を公開）",
                DocUrl = $"https://docs.oracle.com/javase/specs/jls/se{version}/html/index.html",
            });
        }

        return Distinct(list);
    }

    /// <summary>
    /// OpenJDK の JEP 0（JEP の索引）。リリース番号の付いた JEP を、その版の機能として読む。
    /// 提供済み（Closed / Delivered）・統合済み・確定（Targeted）・完了のものだけ。
    /// </summary>
    public static IReadOnlyList<SpecRecord> JavaJeps(FetchedDocuments docs)
    {
        var list = new List<SpecRecord>();
        foreach (Match row in RowRegex().Matches(docs.Body(0)))
        {
            var html = row.Value;
            var status = StatusRegex().Match(html);
            var release = ReleaseRegex().Match(html);
            var number = JepNumberRegex().Match(html);
            var title = JepTitleRegex().Match(html);
            if (!status.Success || !release.Success || !number.Success || !title.Success)
            {
                continue;
            }

            var statusText = System.Net.WebUtility.HtmlDecode(status.Groups[1].Value);
            if (!(statusText.Contains("Delivered", StringComparison.Ordinal) || statusText is "Integrated" or "Targeted" or "Completed"))
            {
                continue;
            }

            var releaseText = release.Groups[1].Value;
            if (!releaseText.All(char.IsDigit))
            {
                continue;
            }

            var component = string.Join("/", ComponentRegex().Matches(html).Select(m => System.Net.WebUtility.HtmlDecode(m.Groups[1].Value).Trim()).Where(s => s.Length > 0 && s != "/"));
            var suffix = statusText.Contains("Delivered", StringComparison.Ordinal) ? "" : $"（{statusText}）";
            list.Add(new SpecRecord
            {
                Kind = RecordKind.Feature,
                LangCode = "java",
                Category = releaseText,
                Key = $"JEP {number.Groups[1].Value}: {TextTools.StripTags(title.Groups[1].Value)}{suffix}",
                Value = component,
                DocUrl = "https://openjdk.org/jeps/" + number.Groups[1].Value,
            });
        }

        return Distinct(list);
    }

    // ───────────── PL/SQL ─────────────

    /// <summary>PL/SQL Language Reference の付録 D。表 D-1 が予約語、表 D-2 がキーワード（文脈キーワード扱い）。</summary>
    public static IReadOnlyList<SpecRecord> PlSqlKeywords(FetchedDocuments docs)
    {
        var html = docs.Body(0);
        var url = docs.Url(0);
        // 本文の最初の「Table D-1」「Table D-2」は表へのリンクなので、表の見出し（titleintable）を目印にする
        var t1 = html.IndexOf("Table D-1 PL/SQL", StringComparison.Ordinal);
        var t2 = html.IndexOf("Table D-2 PL/SQL", t1 + 1, StringComparison.Ordinal);
        if (t1 < 0 || t2 < 0)
        {
            return [];
        }

        var t2End = html.IndexOf("</table>", t2, StringComparison.Ordinal);
        var list = new List<SpecRecord>();
        foreach (var word in TableWords(html[t1..t2]))
        {
            list.Add(Item("plsql", SpecCategory.Reserved, word, "PL/SQL の予約語（表 D-1。識別子に使えない）", url));
        }

        foreach (var word in TableWords(html[t2..(t2End < 0 ? html.Length : t2End)]))
        {
            list.Add(Item("plsql", SpecCategory.Contextual, word, "PL/SQL のキーワード（表 D-2。識別子に使えるが非推奨）", url));
        }

        return Distinct(list);

        static IEnumerable<string> TableWords(string fragment)
        {
            foreach (Match row in RowRegex().Matches(fragment))
            {
                var cells = CellRegex().Matches(row.Value).Select(c => TextTools.StripTags(c.Groups[1].Value)).ToList();
                if (cells.Count < 2)
                {
                    continue;
                }

                foreach (var word in cells[1].Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    if (PlSqlWordRegex().IsMatch(word))
                    {
                        yield return word;
                    }
                }
            }
        }
    }

    /// <summary>
    /// 「Changes in This Release for Oracle AI Database PL/SQL Language Reference」。
    /// 新機能の見出しを、その版の機能として読む（「Release 23.x」の見出しがあれば、その後の機能はその更新の版にする）。
    /// </summary>
    public static IReadOnlyList<SpecRecord> PlSqlChanges(FetchedDocuments docs)
    {
        var html = docs.Body(0);
        var url = docs.Url(0);
        var release = ReleaseShortNameRegex().Match(html) is { Success: true } r ? r.Groups[1].Value + "ai" : "?";

        var list = new List<SpecRecord>
        {
            new()
            {
                Kind = RecordKind.Version,
                LangCode = "plsql",
                Key = release,
                Detail = "Oracle AI Database " + release,
                DocUrl = url,
            },
        };

        var version = release;
        foreach (Match h in HeadingRegex().Matches(html))
        {
            var text = TextTools.StripTags(h.Groups[2].Value);
            if (text.Length == 0 || text.StartsWith("Changes in This Release", StringComparison.Ordinal) || text.Contains("Changes in This Release", StringComparison.Ordinal))
            {
                continue;
            }

            if (text.StartsWith("New Features", StringComparison.Ordinal))
            {
                continue;
            }

            if (text.StartsWith("Deprecated", StringComparison.Ordinal) || text.StartsWith("Desupported", StringComparison.Ordinal))
            {
                break;
            }

            var ru = ReleaseUpdateRegex().Match(text);
            if (ru.Success)
            {
                version = $"{release}（{ru.Groups[1].Value}）";
                continue;
            }

            list.Add(Feature("plsql", version, text, url));
        }

        return Distinct(list);
    }

    private static Regex AnchorRegex(string id) => new($@"(?:name|id)=""{Regex.Escape(id)}""", RegexOptions.CultureInvariant);

    [GeneratedRegex(@"jls/se(\d+)/html/index\.html")]
    private static partial Regex JlsLinkRegex();

    [GeneratedRegex(@"/se(\d+)/")]
    private static partial Regex JlsVersionInUrlRegex();

    [GeneratedRegex(@"^(?:_|[a-z][a-z-]*[a-z])$")]
    private static partial Regex JavaWordRegex();

    [GeneratedRegex(@"<tr\b.*?</tr>", RegexOptions.Singleline)]
    private static partial Regex RowRegex();

    [GeneratedRegex(@"<td\b[^>]*>(.*?)</td>", RegexOptions.Singleline)]
    private static partial Regex CellRegex();

    [GeneratedRegex(@"title=""Status: ([^""]+)""")]
    private static partial Regex StatusRegex();

    [GeneratedRegex(@"title=""Release: ([^""]+)""")]
    private static partial Regex ReleaseRegex();

    [GeneratedRegex(@"<td class=""jep"">(\d+)</td>")]
    private static partial Regex JepNumberRegex();

    [GeneratedRegex(@"<td class=""jep"">\d+</td><td><a href=""\d+"">(.*?)</a>", RegexOptions.Singleline)]
    private static partial Regex JepTitleRegex();

    [GeneratedRegex(@"class=""c[lr]"">([^<]*)<")]
    private static partial Regex ComponentRegex();

    [GeneratedRegex(@"^[A-Z][A-Z0-9_$#]*$")]
    private static partial Regex PlSqlWordRegex();

    [GeneratedRegex(@"""release"":\{""short_name"":""(\d+)""")]
    private static partial Regex ReleaseShortNameRegex();

    [GeneratedRegex(@"<h([2-5])\b[^>]*>(.*?)</h\1>", RegexOptions.Singleline)]
    private static partial Regex HeadingRegex();

    [GeneratedRegex(@"Database \d+ai,\s*Release(?:\s+Update)?\s+([\d.]+)")]
    private static partial Regex ReleaseUpdateRegex();
}
