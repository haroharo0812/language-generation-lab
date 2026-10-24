using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Sources.Parsers;

/// <summary>Microsoft の言語（C#・Visual Basic・F#・TypeScript・PowerShell）の公式ページを読む。</summary>
public static partial class MicrosoftParsers
{
    private const string CsKeywordBase = "https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/";
    private const string CsOperatorBase = "https://learn.microsoft.com/dotnet/csharp/language-reference/operators/";
    private const string VbKeywordBase = "https://learn.microsoft.com/dotnet/visual-basic/language-reference/keywords/";
    private const string VbWhatsNew = "https://learn.microsoft.com/dotnet/visual-basic/whats-new/";
    private const string FsBase = "https://learn.microsoft.com/dotnet/fsharp/";

    // ───────────── C# ─────────────

    /// <summary>dotnet/docs の keywords/index.md。「## Contextual keywords」より前が予約語、後が文脈キーワード。</summary>
    public static IReadOnlyList<SpecRecord> CSharpKeywords(FetchedDocuments docs)
    {
        var md = docs.Body(0);
        var split = md.IndexOf("## Contextual keywords", StringComparison.OrdinalIgnoreCase);
        if (split < 0)
        {
            return [];
        }

        var list = new List<SpecRecord>();
        AddMarkdownKeywordLinks(list, "csharp", SpecCategory.Reserved, md[..split], CsKeywordBase, "予約語（@ を付ければ識別子にできる）");
        AddMarkdownKeywordLinks(list, "csharp", SpecCategory.Contextual, md[split..], CsKeywordBase, "文脈キーワード（特定の場所でだけ意味を持つ）");
        return Distinct(list);
    }

    /// <summary>
    /// operators/index.md の「優先順位」の表。上の行ほど優先順位が高い。
    /// 例: 行「x * y, x / y, x % y | Multiplicative」→ 演算子 3 つ、説明「優先順位 5（Multiplicative）」。
    /// </summary>
    public static IReadOnlyList<SpecRecord> CSharpOperators(FetchedDocuments docs)
    {
        var md = docs.Body(0);
        var start = md.IndexOf("## Operator precedence", StringComparison.OrdinalIgnoreCase);
        var end = md.IndexOf("## Operator associativity", StringComparison.OrdinalIgnoreCase);
        if (start < 0 || end < start)
        {
            return [];
        }

        var list = new List<SpecRecord>();
        var rank = 0;
        foreach (var rawLine in md[start..end].Split('\n'))
        {
            var line = rawLine.Trim();
            if (!line.StartsWith('|') || line.StartsWith("| ---", StringComparison.Ordinal) || line.StartsWith("|---", StringComparison.Ordinal)
                || line.Contains("Category or name", StringComparison.Ordinal))
            {
                continue;
            }

            var cells = SplitTableRow(line);
            if (cells.Count < 2)
            {
                continue;
            }

            rank++;
            var category = TextTools.MarkdownToPlain(cells[1]);
            foreach (Match m in OperatorFormRegex().Matches(cells[0]))
            {
                var form = System.Net.WebUtility.HtmlDecode(m.Groups["code"].Success ? m.Groups["code"].Value : m.Groups["html"].Value).Trim();

                // 公式の表は減算だけ en ダッシュ（–）で書かれている。字句としてはハイフンなのでそろえる
                form = form.Replace('–', '-');
                if (form.Length == 0)
                {
                    continue;
                }

                var link = m.Groups["link"].Success ? TextTools.ResolveDocsLink(CsOperatorBase, m.Groups["link"].Value) : CsOperatorBase;
                list.Add(new SpecRecord
                {
                    Kind = RecordKind.Item,
                    LangCode = "csharp",
                    Category = SpecCategory.Operator,
                    Key = form,
                    Value = $"優先順位 {rank}（{category}）",
                    DocUrl = link,
                });
            }
        }

        return Distinct(list);
    }

    /// <summary>dotnet/csharplang の Language-Version-History.md。見出しが版、箇条書きが機能。</summary>
    public static IReadOnlyList<SpecRecord> CSharpVersions(FetchedDocuments docs)
    {
        var list = new List<SpecRecord>();
        string? version = null;
        foreach (var rawLine in docs.Body(0).Split('\n'))
        {
            var line = rawLine.TrimEnd('\r');
            var heading = CsVersionHeadingRegex().Match(line);
            if (heading.Success)
            {
                version = heading.Groups["ver"].Value;
                list.Add(new SpecRecord
                {
                    Kind = RecordKind.Version,
                    LangCode = "csharp",
                    Key = version,
                    Detail = TextTools.MarkdownToPlain(heading.Groups["rest"].Value),
                    DocUrl = "https://learn.microsoft.com/dotnet/csharp/whats-new/csharp-version-history",
                });
                continue;
            }

            if (version is null || !line.StartsWith("- ", StringComparison.Ordinal))
            {
                continue;
            }

            var (title, url) = BulletTitle(line[2..]);
            if (title.Length > 0)
            {
                list.Add(Feature("csharp", version, title, url));
            }
        }

        return Distinct(list);
    }

    // ───────────── Visual Basic ─────────────

    public static IReadOnlyList<SpecRecord> VbKeywords(FetchedDocuments docs)
    {
        var md = docs.Body(0);
        var reserved = md.IndexOf("## Reserved keywords", StringComparison.OrdinalIgnoreCase);
        var unreserved = md.IndexOf("## Unreserved keywords", StringComparison.OrdinalIgnoreCase);
        var related = md.IndexOf("## Related", StringComparison.OrdinalIgnoreCase);
        if (reserved < 0 || unreserved < reserved)
        {
            return [];
        }

        var list = new List<SpecRecord>();
        AddMarkdownKeywordLinks(list, "vb", SpecCategory.Reserved, md[reserved..unreserved], VbKeywordBase, "予約キーワード（[ ] で囲めば名前にできる）");
        AddMarkdownKeywordLinks(list, "vb", SpecCategory.Contextual, md[unreserved..(related > unreserved ? related : md.Length)], VbKeywordBase, "予約されていないキーワード（名前にも使えるが非推奨）");
        return Distinct(list);
    }

    /// <summary>
    /// whats-new/index.md の「Visual Basic 17.13 / Visual Studio 2026」と次の行の機能の一覧、
    /// および「## Visual Basic 17.13」の節にある機能の見出しを読む。
    /// </summary>
    public static IReadOnlyList<SpecRecord> VbVersions(FetchedDocuments docs)
    {
        var lines = docs.Body(0).Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        var list = new List<SpecRecord>();
        var sectionStart = Array.FindIndex(lines, l => l.StartsWith("## Visual Basic ", StringComparison.Ordinal));
        var headerEnd = sectionStart < 0 ? lines.Length : sectionStart;

        for (var i = 0; i < headerEnd; i++)
        {
            var m = VbVersionLineRegex().Match(lines[i]);
            if (!m.Success)
            {
                continue;
            }

            var version = m.Groups["ver"].Success && m.Groups["ver"].Value.Length > 0
                ? m.Groups["ver"].Value
                : "（" + m.Groups["vs"].Value.Trim() + "）";
            list.Add(new SpecRecord
            {
                Kind = RecordKind.Version,
                LangCode = "vb",
                Key = version,
                Detail = m.Groups["vs"].Value.Trim(),
                DocUrl = VbWhatsNew,
            });

            var next = i + 1 < headerEnd ? lines[i + 1].Trim() : "";
            if (next.Length > 0 && !next.StartsWith("For new features", StringComparison.OrdinalIgnoreCase))
            {
                foreach (var part in TextTools.MarkdownToPlain(next.TrimEnd('\\')).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
                {
                    list.Add(Feature("vb", version, part, VbWhatsNew));
                }
            }
        }

        string? current = null;
        var sawItem = false;
        for (var i = Math.Max(sectionStart, 0); i < lines.Length && sectionStart >= 0; i++)
        {
            var line = lines[i];
            var head = VbSectionRegex().Match(line);
            if (head.Success)
            {
                current = head.Groups["ver"].Value;
                sawItem = false;
                continue;
            }

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                current = null;
                continue;
            }

            if (current is null)
            {
                continue;
            }

            var trimmed = line.Trim();
            string? title = null;
            if (trimmed.StartsWith('[') && trimmed.Contains("](", StringComparison.Ordinal) && trimmed.EndsWith(')'))
            {
                title = TextTools.MarkdownToPlain(trimmed);
            }
            else if (trimmed.StartsWith("**", StringComparison.Ordinal) && trimmed.EndsWith("**", StringComparison.Ordinal))
            {
                title = TextTools.MarkdownToPlain(trimmed);
            }
            else if (!sawItem && trimmed.Length > 0 && !trimmed.StartsWith("```", StringComparison.Ordinal))
            {
                // 節が 1 段落だけのとき（例:「Visual Basic 17.0 enables …」）は、その文を機能として扱う
                var plain = TextTools.MarkdownToPlain(trimmed);
                title = plain.Length > 160 ? plain[..160] + "…" : plain;
            }

            if (title is { Length: > 0 })
            {
                sawItem = true;
                list.Add(Feature("vb", current, title, VbWhatsNew + "#visual-basic-" + current.Replace(".", "", StringComparison.Ordinal)));
            }
        }

        return Distinct(list);
    }

    // ───────────── F# ─────────────

    /// <summary>
    /// keyword-reference.md。表の語は予約語（説明つき）、OCaml 由来の語も予約語、
    /// 「将来のために予約」の語は将来の予約、「予約を解除した」表の語は予約を解除。
    /// </summary>
    public static IReadOnlyList<SpecRecord> FSharpKeywords(FetchedDocuments docs)
    {
        var md = docs.Body(0);
        var list = new List<SpecRecord>();
        var mode = "";
        foreach (var raw in md.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("## F# Keyword Table", StringComparison.OrdinalIgnoreCase))
            {
                mode = "table";
                continue;
            }

            if (line.Contains("keywords in the OCaml language", StringComparison.OrdinalIgnoreCase))
            {
                mode = "ocaml";
                continue;
            }

            if (line.Contains("reserved as keywords for future expansion", StringComparison.OrdinalIgnoreCase))
            {
                mode = "future";
                continue;
            }

            if (line.Contains("were once reserved", StringComparison.OrdinalIgnoreCase))
            {
                mode = "released";
                continue;
            }

            if (line.StartsWith("## See also", StringComparison.OrdinalIgnoreCase))
            {
                break;
            }

            if (mode == "table" && line.StartsWith("|`", StringComparison.Ordinal))
            {
                var cells = SplitTableRow(line);
                if (cells.Count >= 3)
                {
                    var term = cells[0].Trim('`', ' ');
                    var link = MdLinkTargetRegex().Match(cells[1]);
                    list.Add(Item("fsharp", SpecCategory.Reserved, term, TextTools.MarkdownToPlain(cells[2]),
                        link.Success ? TextTools.ResolveDocsLink(FsBase + "language-reference/", link.Groups[1].Value) : FsBase + "language-reference/keyword-reference"));
                }
            }
            else if (mode is "ocaml" or "future" && line.StartsWith("- `", StringComparison.Ordinal))
            {
                var term = line[2..].Trim().Trim('`');
                list.Add(Item("fsharp", mode == "ocaml" ? SpecCategory.Reserved : SpecCategory.Future, term,
                    mode == "ocaml" ? "OCaml のキーワードなので予約（--mlcompatibility で識別子に使える）" : "将来の拡張のために予約",
                    FsBase + "language-reference/keyword-reference"));
            }
            else if (mode == "released" && line.StartsWith("| `", StringComparison.Ordinal))
            {
                var cells = SplitTableRow(line);
                if (cells.Count >= 2)
                {
                    list.Add(Item("fsharp", SpecCategory.Released, cells[0].Trim('`', ' '), "F# 4.1 で予約を解除: " + TextTools.MarkdownToPlain(cells[1]),
                        FsBase + "language-reference/keyword-reference"));
                }
            }
        }

        return Distinct(list);
    }

    /// <summary>docs/fsharp/toc.yml の「What's new」の項目（F# 10・F# 9 …）を版として読む。</summary>
    public static IReadOnlyList<SpecRecord> FSharpVersions(FetchedDocuments docs)
    {
        var list = new List<SpecRecord>();
        foreach (Match m in FsTocRegex().Matches(docs.Body(0)))
        {
            var version = m.Groups["ver"].Value;
            var href = m.Groups["href"].Value;
            list.Add(new SpecRecord
            {
                Kind = RecordKind.Version,
                LangCode = "fsharp",
                Key = version,
                DocUrl = TextTools.ResolveDocsLink(FsBase, href),
                Detail = "What's new in F# " + version,
            });
        }

        return Distinct(list);
    }

    // ───────────── TypeScript ─────────────

    /// <summary>
    /// TypeScript 7 のコンパイラー（Go 製）のソース。scanner.go の textToKeyword が「キーワードの一覧」、
    /// kind_generated.go の並び順と First/Last の境界が「予約語・将来の予約・文脈キーワード」の区分。
    /// textToToken は記号（演算子・区切り）の一覧。
    /// </summary>
    public static IReadOnlyList<SpecRecord> TypeScriptKeywords(FetchedDocuments docs)
    {
        var scanner = docs.Body(0);
        var kinds = docs.Body(1);

        var order = new Dictionary<string, int>(StringComparer.Ordinal);
        var constBlock = kinds.IndexOf("const (", StringComparison.Ordinal);
        if (constBlock >= 0)
        {
            var index = 0;
            foreach (var raw in kinds[constBlock..].Split('\n').Skip(1))
            {
                var line = raw.Trim();
                if (line.StartsWith(')'))
                {
                    break;
                }

                var m = KindNameRegex().Match(line);
                if (m.Success && !line.Contains(" = Kind", StringComparison.Ordinal))
                {
                    order[m.Groups[1].Value] = index++;
                }
            }
        }

        int Bound(string name)
        {
            var m = Regex.Match(kinds, @"\b" + name + @"\s*=\s*(Kind\w+)");
            return m.Success && order.TryGetValue(m.Groups[1].Value, out var v) ? v : -1;
        }

        var firstReserved = Bound("KindFirstReservedWord");
        var lastReserved = Bound("KindLastReservedWord");
        var firstFuture = Bound("KindFirstFutureReservedWord");
        var lastFuture = Bound("KindLastFutureReservedWord");
        var firstContextual = Bound("KindFirstContextualKeyword");
        var lastContextual = Bound("KindLastContextualKeyword");

        const string doc = "https://www.typescriptlang.org/docs/handbook/2/everyday-types.html";
        var list = new List<SpecRecord>();
        var keywordMap = Block(scanner, "var textToKeyword");
        foreach (Match m in GoMapEntryRegex().Matches(keywordMap))
        {
            var term = m.Groups["key"].Value;
            var kind = m.Groups["kind"].Value;
            if (!order.TryGetValue(kind, out var pos))
            {
                continue;
            }

            string category;
            string summary;
            if (pos >= firstReserved && pos <= lastReserved)
            {
                (category, summary) = (SpecCategory.Reserved, "予約語（JavaScript と同じ）");
            }
            else if (pos >= firstFuture && pos <= lastFuture)
            {
                (category, summary) = (SpecCategory.Future, "strict モードで予約される語（JavaScript の将来の予約語）");
            }
            else if (pos >= firstContextual && pos <= lastContextual)
            {
                (category, summary) = (SpecCategory.Contextual, "文脈キーワード（型の書き方などで意味を持つ）");
            }
            else
            {
                continue;
            }

            list.Add(Item("typescript", category, term, summary + "・内部名 " + kind, doc));
        }

        var tokenMap = Block(scanner, "var textToToken");
        foreach (Match m in GoMapEntryRegex().Matches(tokenMap))
        {
            var term = m.Groups["key"].Value;
            if (term.Length == 0 || char.IsLetter(term[0]))
            {
                continue;
            }

            list.Add(Item("typescript", SpecCategory.Operator, term, "記号・内部名 " + m.Groups["kind"].Value,
                "https://www.typescriptlang.org/docs/handbook/2/basic-types.html"));
        }

        return Distinct(list);
    }

    /// <summary>GitHub Releases の一覧（v7.0.2 など）。プレリリースはプレビューとして記録する。</summary>
    public static IReadOnlyList<SpecRecord> GitHubReleases(FetchedDocuments docs, string langCode, Func<string, string, bool, string>? channel = null)
    {
        var list = new List<SpecRecord>();
        using var json = JsonDocument.Parse(docs.Body(docs.Documents.Count - 1));
        foreach (var release in json.RootElement.EnumerateArray())
        {
            var tag = release.GetProperty("tag_name").GetString() ?? "";
            var m = ReleaseTagRegex().Match(tag);
            if (!m.Success)
            {
                continue;
            }

            var version = m.Groups[1].Value;
            var prerelease = release.TryGetProperty("prerelease", out var pre) && pre.GetBoolean();
            var published = release.TryGetProperty("published_at", out var p) ? TextTools.ParseLooseDate(p.GetString()) : null;
            list.Add(new SpecRecord
            {
                Kind = RecordKind.Version,
                LangCode = langCode,
                Key = version,
                Value = TextTools.DateText(published),
                Channel = channel?.Invoke(version, tag, prerelease) ?? (prerelease ? "プレビュー" : "安定版"),
                DocUrl = release.TryGetProperty("html_url", out var u) ? u.GetString() ?? "" : "",
                Detail = release.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "",
            });
        }

        return Distinct(list);
    }

    // ───────────── PowerShell ─────────────

    public static IReadOnlyList<SpecRecord> PowerShellKeywords(FetchedDocuments docs)
    {
        var md = docs.Body(docs.Documents.Count - 1);
        const string doc = "https://learn.microsoft.com/powershell/module/microsoft.powershell.core/about/about_language_keywords";
        var list = new List<SpecRecord>();
        var inWorkflow = false;
        foreach (var raw in md.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith("| `", StringComparison.Ordinal))
            {
                var cells = SplitTableRow(line);
                if (cells.Count < 2)
                {
                    continue;
                }

                var term = cells[0].Trim('`', ' ');
                var refs = TextTools.MarkdownToPlain(RefLinkRegex().Replace(cells[1], "$1"));
                var future = refs.Contains("Reserved for future use", StringComparison.OrdinalIgnoreCase);
                list.Add(Item("powershell", future ? SpecCategory.Future : SpecCategory.Reserved, term,
                    future ? "将来のために予約" : "関連: " + refs, doc + "#" + term));
            }
            else if (line.Contains("used by PowerShell workflows", StringComparison.OrdinalIgnoreCase))
            {
                inWorkflow = true;
            }
            else if (inWorkflow && line.StartsWith("- `", StringComparison.Ordinal))
            {
                list.Add(Item("powershell", SpecCategory.Contextual, line[2..].Trim().Trim('`'),
                    "ワークフロー専用（Windows PowerShell 5.1 だけで使える）", doc));
            }
            else if (inWorkflow && line.StartsWith("## ", StringComparison.Ordinal))
            {
                inWorkflow = false;
            }
        }

        return Distinct(list);
    }

    /// <summary>
    /// 1 ページ目: tools/metadata.json（LTS の系列を知るため）、2 ページ目: GitHub Releases。
    /// LTS の系列（7.4・7.6 など）の安定版は「LTS」として記録する。
    /// </summary>
    public static IReadOnlyList<SpecRecord> PowerShellVersions(FetchedDocuments docs)
    {
        var ltsSeries = new HashSet<string>(StringComparer.Ordinal);
        try
        {
            using var meta = JsonDocument.Parse(docs.Body(0));
            if (meta.RootElement.TryGetProperty("LTSReleaseTag", out var lts) && lts.ValueKind == JsonValueKind.Array)
            {
                foreach (var tag in lts.EnumerateArray())
                {
                    var m = ReleaseTagRegex().Match(tag.GetString() ?? "");
                    if (m.Success)
                    {
                        ltsSeries.Add(Series(m.Groups[1].Value));
                    }
                }
            }
        }
        catch (JsonException)
        {
            // metadata.json が読めなくても、版の一覧そのものは読める
        }

        return GitHubReleases(docs, "powershell", (version, _, prerelease) =>
            prerelease ? "プレビュー" : ltsSeries.Contains(Series(version)) ? "LTS" : "安定版");

        static string Series(string version)
        {
            var parts = version.Split('.');
            return parts.Length >= 2 ? parts[0] + "." + parts[1] : version;
        }
    }

    /// <summary>PowerShell-Docs の最新版のフォルダー（7.6 など）を、tools/metadata.json の安定版から決める。</summary>
    public static string PowerShellDocsSeries(string metadataJson)
    {
        using var meta = JsonDocument.Parse(metadataJson);
        var tag = meta.RootElement.GetProperty("StableReleaseTag").GetString() ?? "";
        var m = ReleaseTagRegex().Match(tag);
        if (!m.Success)
        {
            throw new InvalidDataException("metadata.json の StableReleaseTag を読めません: " + tag);
        }

        var parts = m.Groups[1].Value.Split('.');
        return parts[0] + "." + parts[1];
    }

    // ───────────── 共通 ─────────────

    internal static void AddMarkdownKeywordLinks(List<SpecRecord> list, string lang, string category, string section, string baseUrl, string summary)
    {
        foreach (var raw in section.Split('\n'))
        {
            var line = raw.Trim();
            if (!line.StartsWith("[`", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (Match m in KeywordLinkRegex().Matches(line))
            {
                var term = m.Groups["term"].Value.Trim();
                if (term.Length == 0)
                {
                    continue;
                }

                list.Add(Item(lang, category, term, summary, TextTools.ResolveDocsLink(baseUrl, m.Groups["link"].Value)));
            }
        }
    }

    internal static SpecRecord Item(string lang, string category, string term, string summary, string url) => new()
    {
        Kind = RecordKind.Item,
        LangCode = lang,
        Category = category,
        Key = term,
        Value = summary,
        DocUrl = url,
    };

    internal static SpecRecord Feature(string lang, string version, string title, string url) => new()
    {
        Kind = RecordKind.Feature,
        LangCode = lang,
        Category = version,
        Key = title.Length > 300 ? title[..300] : title,
        DocUrl = url,
    };

    /// <summary>「[題名](URL): 説明」「題名: 説明」の箇条書きから題名と URL を取り出す。</summary>
    internal static (string Title, string Url) BulletTitle(string bullet)
    {
        var text = bullet.Trim();
        var link = LeadingLinkRegex().Match(text);
        if (link.Success)
        {
            return (TextTools.MarkdownToPlain(link.Groups["title"].Value), link.Groups["url"].Value);
        }

        var colon = text.IndexOf(": ", StringComparison.Ordinal);
        var title = colon > 0 ? text[..colon] : text;
        return (TextTools.MarkdownToPlain(title), "");
    }

    internal static List<string> SplitTableRow(string line)
    {
        // 「\|」は表の区切りではなく文字の | なので、先に退避してから分ける
        var safe = line.Replace("\\|", "\u0001", StringComparison.Ordinal).Trim();
        if (safe.StartsWith('|'))
        {
            safe = safe[1..];
        }

        if (safe.EndsWith('|'))
        {
            safe = safe[..^1];
        }

        return safe.Split('|').Select(c => c.Replace("\u0001", "|", StringComparison.Ordinal).Trim()).ToList();
    }

    internal static List<SpecRecord> Distinct(IEnumerable<SpecRecord> records)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var list = new List<SpecRecord>();
        foreach (var record in records)
        {
            if (seen.Add(record.Identity))
            {
                list.Add(record);
            }
        }

        return list;
    }

    private static string Block(string source, string header)
    {
        var start = source.IndexOf(header, StringComparison.Ordinal);
        if (start < 0)
        {
            return "";
        }

        var end = source.IndexOf("\n}", start, StringComparison.Ordinal);
        return end < 0 ? source[start..] : source[start..end];
    }

    [GeneratedRegex(@"\[`(?<term>[^`]+)`\]\((?<link>[^)\s]+)\)")]
    private static partial Regex KeywordLinkRegex();

    [GeneratedRegex(@"\[(?:`(?<code>[^`]+)`|<code>(?<html>.*?)</code>)\]\((?<link>[^)\s]+)\)|`(?<code>[^`]+)`|<code>(?<html>.*?)</code>")]
    private static partial Regex OperatorFormRegex();

    [GeneratedRegex(@"^#\s+\[?C#\s+(?<ver>[\d.]+)\]?(?:\([^)]*\))?\s*-\s*(?<rest>.+)$")]
    private static partial Regex CsVersionHeadingRegex();

    [GeneratedRegex(@"^\[(?<title>[^\]]+)\]\((?<url>[^)\s]+)\)")]
    private static partial Regex LeadingLinkRegex();

    [GeneratedRegex(@"^Visual Basic(?: (?<ver>[\d.]+))? / (?<vs>Visual Studio[^\\]*)\\?\s*$")]
    private static partial Regex VbVersionLineRegex();

    [GeneratedRegex(@"^## Visual Basic (?<ver>[\d.]+)\s*$")]
    private static partial Regex VbSectionRegex();

    [GeneratedRegex(@"\]\(([^)\s]+)\)")]
    private static partial Regex MdLinkTargetRegex();

    [GeneratedRegex(@"name:\s*F#\s*(?<ver>[\d.]+)\s*\r?\n\s*href:\s*(?<href>whats-new/\S+)")]
    private static partial Regex FsTocRegex();

    [GeneratedRegex(@"^(Kind\w+)")]
    private static partial Regex KindNameRegex();

    [GeneratedRegex(@"""(?<key>[^""]+)""\s*:\s*ast\.(?<kind>Kind\w+)")]
    private static partial Regex GoMapEntryRegex();

    [GeneratedRegex(@"^v(\d+\.\d+(?:\.\d+)?(?:-[0-9A-Za-z.]+)?)$")]
    private static partial Regex ReleaseTagRegex();

    [GeneratedRegex(@"\[([^\]]+)\]\[\d+\]")]
    private static partial Regex RefLinkRegex();

    internal static string Invariant(int value) => value.ToString(CultureInfo.InvariantCulture);
}
