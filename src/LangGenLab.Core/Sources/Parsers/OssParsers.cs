using System.Text.Json;
using System.Text.RegularExpressions;
using LangGenLab.Core.Models;
using static LangGenLab.Core.Sources.Parsers.MicrosoftParsers;

namespace LangGenLab.Core.Sources.Parsers;

/// <summary>OSS の言語（Python・Rust・Go・Ruby・PHP）の公式ページを読む。</summary>
public static partial class OssParsers
{
    // ───────────── Python ─────────────

    /// <summary>
    /// CPython の Lib/keyword.py。文法ファイル（Grammar/python.gram）から自動生成される公式の一覧で、
    /// kwlist が予約語、softkwlist がソフトキーワード（match・case・type など、特定の場所でだけキーワード）。
    /// </summary>
    public static IReadOnlyList<SpecRecord> PythonKeywords(FetchedDocuments docs)
    {
        var text = docs.Body(0);
        var list = new List<SpecRecord>();
        foreach (var word in PyList(text, "kwlist"))
        {
            list.Add(Item("python", SpecCategory.Reserved, word, "キーワード（keyword.kwlist。識別子に使えない）",
                "https://docs.python.org/3/reference/lexical_analysis.html#keywords"));
        }

        foreach (var word in PyList(text, "softkwlist"))
        {
            list.Add(Item("python", SpecCategory.Contextual, word, "ソフトキーワード（keyword.softkwlist。特定の文脈だけでキーワード）",
                "https://docs.python.org/3/reference/lexical_analysis.html#soft-keywords"));
        }

        return Distinct(list);

        static IEnumerable<string> PyList(string source, string name)
        {
            var m = Regex.Match(source, @"^" + name + @"\s*=\s*\[(.*?)\]", RegexOptions.Singleline | RegexOptions.Multiline);
            if (!m.Success)
            {
                yield break;
            }

            foreach (Match w in QuotedRegex().Matches(m.Groups[1].Value))
            {
                yield return w.Groups[1].Value;
            }
        }
    }

    /// <summary>peps.python.org/api/release-cycle.json（開発者ガイドの版の表と同じ元データ）。</summary>
    public static IReadOnlyList<SpecRecord> PythonVersions(FetchedDocuments docs)
    {
        var list = new List<SpecRecord>();
        using var json = JsonDocument.Parse(docs.Body(0));
        foreach (var entry in json.RootElement.EnumerateObject())
        {
            var value = entry.Value;
            var status = value.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "";
            var first = value.TryGetProperty("first_release", out var f) ? f.GetString() : null;
            var eol = value.TryGetProperty("end_of_life", out var e) ? e.GetString() ?? "" : "";
            var pep = value.TryGetProperty("pep", out var p) && p.ValueKind == JsonValueKind.Number ? p.GetInt32() : 0;
            list.Add(new SpecRecord
            {
                Kind = RecordKind.Version,
                LangCode = "python",
                Key = entry.Name,
                Value = TextTools.DateText(TextTools.ParseLooseDate(first)),
                Channel = status switch
                {
                    "feature" => "開発中",
                    "prerelease" => "プレリリース",
                    "bugfix" => "保守（バグ修正）",
                    "security" => "セキュリティ修正のみ",
                    "end-of-life" => "サポート終了",
                    _ => status,
                },
                Detail = $"サポート終了 {eol}" + (pep > 0 ? $"・リリース計画 PEP {pep}" : ""),
                DocUrl = pep > 0 ? $"https://peps.python.org/pep-{pep:0000}/" : "https://devguide.python.org/versions/",
            });
        }

        return Distinct(list);
    }

    // ───────────── Rust ─────────────

    /// <summary>The Rust Reference の keywords.md。strict・reserved・weak の 3 つの文法ブロックを読む。</summary>
    public static IReadOnlyList<SpecRecord> RustKeywords(FetchedDocuments docs)
    {
        var md = docs.Body(0);
        var list = new List<SpecRecord>();
        Add("STRICT_KEYWORDS", SpecCategory.Reserved, "厳格なキーワード（決まった場所でしか使えない）", "strict-keywords");
        Add("RESERVED_KEYWORDS", SpecCategory.Future, "将来のために予約（まだ使われていない）", "reserved-keywords");
        Add("WEAK_KEYWORDS", SpecCategory.Contextual, "弱いキーワード（特定の文脈でだけ意味を持つ）", "weak-keywords");
        return Distinct(list);

        void Add(string rule, string category, string summary, string anchor)
        {
            var start = md.IndexOf("@root " + rule, StringComparison.Ordinal);
            if (start < 0)
            {
                return;
            }

            var end = md.IndexOf("```", start, StringComparison.Ordinal);
            var block = md[start..(end < 0 ? md.Length : end)];
            foreach (Match m in BacktickRegex().Matches(block))
            {
                list.Add(Item("rust", category, m.Groups[1].Value, summary, "https://doc.rust-lang.org/reference/keywords.html#" + anchor));
            }
        }
    }

    /// <summary>
    /// rust-lang/rust の RELEASES.md。「Version 1.99.0 (2026-10-01)」が版、
    /// 新しいほうから <paramref name="featureVersions"/> 版ぶんは「Language」節の箇条書きを機能として読む。
    /// </summary>
    public static IReadOnlyList<SpecRecord> RustVersions(FetchedDocuments docs, int featureVersions = 24)
    {
        var lines = docs.Body(0).Split('\n');
        var list = new List<SpecRecord>();
        string? version = null;
        var inLanguage = false;
        var minorCount = 0;
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd('\r');
            var head = RustVersionRegex().Match(line);
            if (head.Success)
            {
                version = head.Groups[1].Value;
                inLanguage = false;
                if (version.EndsWith(".0", StringComparison.Ordinal))
                {
                    minorCount++;
                }

                var anchor = "version-" + version.Replace(".", "", StringComparison.Ordinal) + "-" + head.Groups[2].Value;
                list.Add(new SpecRecord
                {
                    Kind = RecordKind.Version,
                    LangCode = "rust",
                    Key = version,
                    Value = head.Groups[2].Value,
                    Channel = version.EndsWith(".0", StringComparison.Ordinal) ? "安定版" : "修正版",
                    DocUrl = "https://github.com/rust-lang/rust/blob/main/RELEASES.md#" + anchor,
                });
                continue;
            }

            if (line == "Language" && i + 1 < lines.Length && lines[i + 1].StartsWith("---", StringComparison.Ordinal))
            {
                inLanguage = true;
                continue;
            }

            if (inLanguage && i + 1 < lines.Length && lines[i + 1].TrimEnd('\r').StartsWith("---", StringComparison.Ordinal) && line.Length > 0)
            {
                inLanguage = false;
                continue;
            }

            if (inLanguage && version is not null && minorCount <= featureVersions && line.StartsWith("- ", StringComparison.Ordinal))
            {
                var (title, url) = BulletTitle(line[2..]);
                var plain = TextTools.MarkdownToPlain(line[2..]);
                list.Add(Feature("rust", version, plain.Length > 0 ? plain : title, url));
            }
        }

        return Distinct(list);
    }

    // ───────────── Go ─────────────

    /// <summary>The Go Programming Language Specification の Keywords と Operators and punctuation。</summary>
    public static IReadOnlyList<SpecRecord> GoKeywords(FetchedDocuments docs)
    {
        var html = docs.Body(0);
        var specVersion = GoSubtitleRegex().Match(html) is { Success: true } sub ? TextTools.StripTags(sub.Groups[1].Value) : "";
        var list = new List<SpecRecord>();
        foreach (var word in PreAfter(html, "id=\"Keywords\"").Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            list.Add(Item("go", SpecCategory.Reserved, word, "予約されたキーワード（" + specVersion + "）", "https://go.dev/ref/spec#Keywords"));
        }

        foreach (var op in PreAfter(html, "id=\"Operators_and_punctuation\"").Split((char[])[' ', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries))
        {
            list.Add(Item("go", SpecCategory.Operator, op, "演算子・区切り（" + specVersion + "）", "https://go.dev/ref/spec#Operators_and_punctuation"));
        }

        return Distinct(list);

        static string PreAfter(string source, string marker)
        {
            var at = source.IndexOf(marker, StringComparison.Ordinal);
            if (at < 0)
            {
                return "";
            }

            var pre = source.IndexOf("<pre", at, StringComparison.Ordinal);
            var gt = source.IndexOf('>', pre);
            var end = source.IndexOf("</pre>", gt, StringComparison.Ordinal);
            return pre < 0 || end < 0 ? "" : TextTools.StripTagsKeepLines(source[(gt + 1)..end]);
        }
    }

    /// <summary>go.dev/doc/devel/release。「go1.27.0 (released 2026-08-19)」が大きな版、「go1.27.1 (released …)」が修正版。</summary>
    public static IReadOnlyList<SpecRecord> GoVersions(FetchedDocuments docs)
    {
        var text = WhiteRegex().Replace(docs.Body(0), " ");
        var list = new List<SpecRecord>();
        foreach (Match m in GoReleaseRegex().Matches(text))
        {
            var version = m.Groups["ver"].Value["go".Length..];
            var major = !version.Contains('.') || version.Count(c => c == '.') == 1 || version.EndsWith(".0", StringComparison.Ordinal);
            var series = string.Join('.', version.Split('.').Take(2));
            list.Add(new SpecRecord
            {
                Kind = RecordKind.Version,
                LangCode = "go",
                Key = version,
                Value = m.Groups["date"].Value,
                Channel = major ? "安定版" : "修正版",
                DocUrl = major ? "https://go.dev/doc/go" + series : "https://go.dev/doc/devel/release#go" + version,
            });
        }

        return Distinct(list);
    }

    // ───────────── Ruby ─────────────

    /// <summary>ruby/ruby の doc/syntax/keywords.rdoc。「word::」の行がキーワード、その下の字下げした文が説明。</summary>
    public static IReadOnlyList<SpecRecord> RubyKeywords(FetchedDocuments docs)
    {
        var lines = docs.Body(0).Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        var list = new List<SpecRecord>();
        for (var i = 0; i < lines.Length; i++)
        {
            var m = RdocTermRegex().Match(lines[i]);
            if (!m.Success)
            {
                continue;
            }

            var description = new List<string>();
            for (var j = i + 1; j < lines.Length && lines[j].StartsWith("  ", StringComparison.Ordinal); j++)
            {
                description.Add(lines[j].Trim());
            }

            var summary = RdocMarkupRegex().Replace(string.Join(' ', description), "$1");
            summary = summary.Replace("+", "", StringComparison.Ordinal).Replace("<code>", "", StringComparison.Ordinal).Replace("</code>", "", StringComparison.Ordinal);
            list.Add(Item("ruby", SpecCategory.Reserved, m.Groups[1].Value, summary, "https://docs.ruby-lang.org/en/master/syntax/keywords_rdoc.html"));
        }

        return Distinct(list);
    }

    /// <summary>ruby/www.ruby-lang.org の _data/releases.yml（公式サイトのリリース一覧の元データ）。</summary>
    public static IReadOnlyList<SpecRecord> RubyVersions(FetchedDocuments docs)
    {
        var list = new List<SpecRecord>();
        foreach (Match m in RubyReleaseRegex().Matches(docs.Body(0)))
        {
            var version = m.Groups["ver"].Value.Trim().Trim('"');
            var post = m.Groups["post"].Success ? m.Groups["post"].Value.Trim() : "";
            var preview = version.Contains("preview", StringComparison.Ordinal) || version.Contains("rc", StringComparison.Ordinal);
            list.Add(new SpecRecord
            {
                Kind = RecordKind.Version,
                LangCode = "ruby",
                Key = version,
                Value = m.Groups["date"].Value.Trim(),
                Channel = preview ? "プレビュー" : "安定版",
                DocUrl = post.Length > 0 ? "https://www.ruby-lang.org" + post : "https://www.ruby-lang.org/en/downloads/releases/",
            });
        }

        return Distinct(list);
    }

    // ───────────── PHP ─────────────

    /// <summary>
    /// php/doc-en の appendices/reserved.xml（php.net のマニュアルの原典）。
    /// 「PHP Keywords」「Compile-time constants」「Reserved words」は予約語、「Soft reserved words」は将来の予約。
    /// </summary>
    public static IReadOnlyList<SpecRecord> PhpKeywords(FetchedDocuments docs)
    {
        var xml = docs.Body(0);
        var list = new List<SpecRecord>();
        Add("PHP Keywords", SpecCategory.Reserved, "キーワード（クラス名・関数名などに使えない）", "https://www.php.net/manual/en/reserved.keywords.php");
        Add("Compile-time constants", SpecCategory.Reserved, "コンパイル時定数", "https://www.php.net/manual/en/reserved.keywords.php");
        Add("Reserved words", SpecCategory.Reserved, "予約語（クラス・インターフェース・トレイトの名前に使えない）", "https://www.php.net/manual/en/reserved.other-reserved-words.php");
        Add("Soft reserved words", SpecCategory.Future, "ソフト予約語（今は使えるが、将来のために避けるべき）", "https://www.php.net/manual/en/reserved.other-reserved-words.php");
        return Distinct(list);

        void Add(string title, string category, string summary, string url)
        {
            var at = xml.IndexOf("<title>" + title + "</title>", StringComparison.Ordinal);
            if (at < 0)
            {
                return;
            }

            var end = xml.IndexOf("</table>", at, StringComparison.Ordinal);
            var table = xml[at..(end < 0 ? xml.Length : end)];
            foreach (Match entry in EntryRegex().Matches(table))
            {
                var text = TextTools.StripTags(entry.Groups[1].Value);
                var word = text.Split((char[])[' ', '('], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
                if (PhpWordRegex().IsMatch(word))
                {
                    list.Add(Item("php", category, word, summary, url));
                }
            }
        }
    }

    /// <summary>php.net の releases API（version=8 の全リリース）。セキュリティ修正のタグが付いた版はその旨を記録する。</summary>
    public static IReadOnlyList<SpecRecord> PhpVersions(FetchedDocuments docs)
    {
        var list = new List<SpecRecord>();
        foreach (var document in docs.Documents)
        {
            using var json = JsonDocument.Parse(document.Body);
            if (json.RootElement.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            foreach (var entry in json.RootElement.EnumerateObject())
            {
                if (!PhpVersionRegex().IsMatch(entry.Name))
                {
                    continue;
                }

                var value = entry.Value;
                var date = value.TryGetProperty("date", out var d) ? TextTools.ParseLooseDate(d.GetString()) : null;
                var security = value.TryGetProperty("tags", out var tags) && tags.ValueKind == JsonValueKind.Array
                    && tags.EnumerateArray().Any(t => t.GetString() == "security");
                var major = entry.Name.Split('.')[0];
                list.Add(new SpecRecord
                {
                    Kind = RecordKind.Version,
                    LangCode = "php",
                    Key = entry.Name,
                    Value = TextTools.DateText(date),
                    Channel = entry.Name.EndsWith(".0", StringComparison.Ordinal) ? "安定版" : security ? "セキュリティ修正" : "修正版",
                    DocUrl = $"https://www.php.net/ChangeLog-{major}.php#{entry.Name}",
                });
            }
        }

        return Distinct(list);
    }

    [GeneratedRegex(@"'([^']*)'")]
    private static partial Regex QuotedRegex();

    [GeneratedRegex(@"`([^`]+)`")]
    private static partial Regex BacktickRegex();

    [GeneratedRegex(@"^Version (\d+\.\d+\.\d+) \((\d{4}-\d{2}-\d{2})\)")]
    private static partial Regex RustVersionRegex();

    [GeneratedRegex(@"<h2 class=""subtitle"">(.*?)</h2>", RegexOptions.Singleline)]
    private static partial Regex GoSubtitleRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteRegex();

    [GeneratedRegex(@"id=""(?<ver>go[\d.]+)"">\s*go[\d.]+\s*\(released (?<date>\d{4}-\d{2}-\d{2})\)")]
    private static partial Regex GoReleaseRegex();

    [GeneratedRegex(@"^(\S+)::\s*$")]
    private static partial Regex RdocTermRegex();

    [GeneratedRegex(@"\{([^}]*)\}\[[^\]]*\]")]
    private static partial Regex RdocMarkupRegex();

    [GeneratedRegex(@"-\s*version:\s*(?<ver>[^\r\n]+)\r?\n\s*date:\s*(?<date>[^\r\n]+)(?:\r?\n\s*post:\s*(?<post>[^\r\n]+))?")]
    private static partial Regex RubyReleaseRegex();

    [GeneratedRegex(@"<entry>(.*?)</entry>", RegexOptions.Singleline)]
    private static partial Regex EntryRegex();

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_]*$")]
    private static partial Regex PhpWordRegex();

    [GeneratedRegex(@"^\d+\.\d+\.\d+$")]
    private static partial Regex PhpVersionRegex();
}
