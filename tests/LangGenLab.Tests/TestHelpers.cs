using LangGenLab.Core.Sources;

namespace LangGenLab.Tests;

/// <summary>2026-10-24 に公式から取得した実物（Fixtures）を返す取得口。URL の一部でファイルを選ぶ。</summary>
internal sealed class FixtureFetcher : IPageFetcher
{
    private static readonly (string UrlPart, string File)[] Map =
    [
        ("csharp/language-reference/keywords/index.md", "cs_kw.txt"),
        ("csharp/language-reference/operators/index.md", "cs_op.txt"),
        ("Language-Version-History.md", "cs_ver.txt"),
        ("visual-basic/language-reference/keywords/index.md", "vb_kw.txt"),
        ("visual-basic/whats-new/index.md", "vb_new.txt"),
        ("fsharp/language-reference/keyword-reference.md", "fs_kw.txt"),
        ("fsharp/toc.yml", "fs_toc.txt"),
        ("scanner/scanner.go", "ts_scan_go.txt"),
        ("ast/kind_generated.go", "ts_kind.txt"),
        ("microsoft/TypeScript/releases", "ts_rel.txt"),
        ("tools/metadata.json", "ps_meta.txt"),
        ("about_Language_Keywords.md", "ps_lk.txt"),
        ("PowerShell/PowerShell/releases", "ps_rel.txt"),
        ("jls/se27/html/jls-3.html", "java_jls25.txt"),
        ("jls/se25/html/jls-3.html", "java_jls25.txt"),
        ("javase/specs/", "java_specs.txt"),
        ("openjdk.org/jeps/0", "jeps.txt"),
        ("plsql-reserved-words-keywords.html", "plsql_kw.txt"),
        ("release-changes.html", "plsql_chg.txt"),
        ("Lib/keyword.py", "py_kw.txt"),
        ("release-cycle.json", "py_cycle.txt"),
        ("src/keywords.md", "rs_kw.txt"),
        ("RELEASES.md", "rs_rel.txt"),
        ("go.dev/ref/spec", "go_spec.txt"),
        ("go.dev/doc/devel/release", "go_rel.txt"),
        ("keywords.rdoc", "rb_kw.txt"),
        ("releases.yml", "rb_rel.txt"),
        ("appendices/reserved.xml", "php_kw.txt"),
        ("php.net/releases", "php_rel.txt"),
    ];

    public List<string> Requested { get; } = [];

    public Task<FetchedDocument> GetAsync(string url, CancellationToken cancellationToken)
    {
        Requested.Add(url);
        var hit = Map.FirstOrDefault(m => url.Contains(m.UrlPart, StringComparison.Ordinal));
        if (hit.File is null)
        {
            return Task.FromResult(new FetchedDocument(url, "", 404));
        }

        return Task.FromResult(new FetchedDocument(url, Fixture(hit.File), 200));
    }

    public static string Fixture(string file) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", file));
}

internal static class SourceRunner
{
    public static async Task<IReadOnlyList<LangGenLab.Core.Models.SpecRecord>> RunAsync(string sourceCode)
    {
        var source = SourceCatalog.Get(sourceCode);
        var fetcher = new FixtureFetcher();
        var urls = await source.GetUrlsAsync(fetcher, CancellationToken.None);
        var docs = new List<FetchedDocument>();
        foreach (var url in urls)
        {
            docs.Add(await fetcher.GetAsync(url, CancellationToken.None));
        }

        return source.Parse(new FetchedDocuments(docs));
    }
}
