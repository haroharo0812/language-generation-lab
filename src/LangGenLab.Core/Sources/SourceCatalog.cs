using LangGenLab.Core.Sources.Parsers;

namespace LangGenLab.Core.Sources;

/// <summary>
/// 定義の取得元の一覧。すべて各言語の公式（言語の持ち主が公開しているページ・原典リポジトリ・API）。
/// 2026-10-24 に実物を取得して形式を確かめた（テストの Fixtures にその実物を置いている）。
/// </summary>
public static class SourceCatalog
{
    private const string DotnetDocsRaw = "https://raw.githubusercontent.com/dotnet/docs/main/docs/";
    private const string PowerShellMetadata = "https://raw.githubusercontent.com/PowerShell/PowerShell/master/tools/metadata.json";

    public static IReadOnlyList<SourceDefinition> All { get; } =
    [
        // ───── Microsoft ─────
        new()
        {
            Code = "cs-keywords", LangCode = "csharp", KindLabel = "キーワード", Title = "C# のキーワードと文脈キーワード（Microsoft Learn の原典）",
            Urls = [DotnetDocsRaw + "csharp/language-reference/keywords/index.md"],
            HomeUrl = "https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/",
            Parse = MicrosoftParsers.CSharpKeywords, MinimumExpected = 100,
        },
        new()
        {
            Code = "cs-operators", LangCode = "csharp", KindLabel = "演算子", Title = "C# の演算子と優先順位（Microsoft Learn の原典）",
            Urls = [DotnetDocsRaw + "csharp/language-reference/operators/index.md"],
            HomeUrl = "https://learn.microsoft.com/dotnet/csharp/language-reference/operators/",
            Parse = MicrosoftParsers.CSharpOperators, MinimumExpected = 40,
        },
        new()
        {
            Code = "cs-versions", LangCode = "csharp", KindLabel = "版と機能", Title = "C# の版ごとの機能（dotnet/csharplang の Language-Version-History）",
            Urls = ["https://raw.githubusercontent.com/dotnet/csharplang/main/Language-Version-History.md"],
            HomeUrl = "https://github.com/dotnet/csharplang/blob/main/Language-Version-History.md",
            Parse = MicrosoftParsers.CSharpVersions, MinimumExpected = 100,
        },
        new()
        {
            Code = "vb-keywords", LangCode = "vb", KindLabel = "キーワード", Title = "Visual Basic のキーワード（Microsoft Learn の原典）",
            Urls = [DotnetDocsRaw + "visual-basic/language-reference/keywords/index.md"],
            HomeUrl = "https://learn.microsoft.com/dotnet/visual-basic/language-reference/keywords/",
            Parse = MicrosoftParsers.VbKeywords, MinimumExpected = 100,
        },
        new()
        {
            Code = "vb-versions", LangCode = "vb", KindLabel = "版と機能", Title = "Visual Basic の新機能（What's new for Visual Basic の原典）",
            Urls = [DotnetDocsRaw + "visual-basic/whats-new/index.md"],
            HomeUrl = "https://learn.microsoft.com/dotnet/visual-basic/whats-new/",
            Parse = MicrosoftParsers.VbVersions, MinimumExpected = 10,
        },
        new()
        {
            Code = "fs-keywords", LangCode = "fsharp", KindLabel = "キーワード", Title = "F# のキーワード（Keyword Reference の原典）",
            Urls = [DotnetDocsRaw + "fsharp/language-reference/keyword-reference.md"],
            HomeUrl = "https://learn.microsoft.com/dotnet/fsharp/language-reference/keyword-reference",
            Parse = MicrosoftParsers.FSharpKeywords, MinimumExpected = 60,
        },
        new()
        {
            Code = "fs-versions", LangCode = "fsharp", KindLabel = "版", Title = "F# の版（F# ドキュメントの目次 What's new）",
            Urls = [DotnetDocsRaw + "fsharp/toc.yml"],
            HomeUrl = "https://learn.microsoft.com/dotnet/fsharp/whats-new/",
            Parse = MicrosoftParsers.FSharpVersions, MinimumExpected = 5,
        },
        new()
        {
            Code = "ts-keywords", LangCode = "typescript", KindLabel = "キーワード・記号", Title = "TypeScript のキーワードと記号（公式コンパイラーのソース scanner.go / kind_generated.go）",
            Urls =
            [
                "https://raw.githubusercontent.com/microsoft/TypeScript/main/tsc/internal/scanner/scanner.go",
                "https://raw.githubusercontent.com/microsoft/TypeScript/main/tsc/internal/ast/kind_generated.go",
            ],
            HomeUrl = "https://github.com/microsoft/TypeScript/tree/main/tsc/internal/scanner",
            Parse = MicrosoftParsers.TypeScriptKeywords, MinimumExpected = 80,
        },
        new()
        {
            Code = "ts-versions", LangCode = "typescript", KindLabel = "版", Title = "TypeScript のリリース（GitHub Releases）",
            Urls = ["https://api.github.com/repos/microsoft/TypeScript/releases?per_page=100"],
            HomeUrl = "https://github.com/microsoft/TypeScript/releases",
            Parse = d => MicrosoftParsers.GitHubReleases(d, "typescript"), MinimumExpected = 10,
        },
        new()
        {
            Code = "ps-keywords", LangCode = "powershell", KindLabel = "キーワード", Title = "PowerShell の言語キーワード（about_Language_Keywords の原典・最新の安定版）",
            ResolveUrlsAsync = async (fetcher, ct) =>
            {
                var meta = await fetcher.GetAsync(PowerShellMetadata, ct).ConfigureAwait(false);
                var series = MicrosoftParsers.PowerShellDocsSeries(meta.Body);
                return
                [
                    PowerShellMetadata,
                    $"https://raw.githubusercontent.com/MicrosoftDocs/PowerShell-Docs/main/reference/{series}/Microsoft.PowerShell.Core/About/about_Language_Keywords.md",
                ];
            },
            HomeUrl = "https://learn.microsoft.com/powershell/module/microsoft.powershell.core/about/about_language_keywords",
            Parse = MicrosoftParsers.PowerShellKeywords, MinimumExpected = 30,
        },
        new()
        {
            Code = "ps-versions", LangCode = "powershell", KindLabel = "版", Title = "PowerShell のリリース（GitHub Releases ＋ LTS の系列）",
            Urls = [PowerShellMetadata, "https://api.github.com/repos/PowerShell/PowerShell/releases?per_page=100"],
            HomeUrl = "https://github.com/PowerShell/PowerShell/releases",
            Parse = MicrosoftParsers.PowerShellVersions, MinimumExpected = 10,
        },

        // ───── Oracle ─────
        new()
        {
            Code = "java-keywords", LangCode = "java", KindLabel = "キーワード", Title = "Java のキーワード（Java 言語仕様 JLS 最新版 §3.9）",
            ResolveUrlsAsync = async (fetcher, ct) =>
            {
                var index = await fetcher.GetAsync(OracleParsers.JavaSpecsIndex, ct).ConfigureAwait(false);
                return [OracleParsers.JavaSpecsIndex, OracleParsers.JlsChapter3Url(OracleParsers.LatestJlsVersion(index.Body))];
            },
            HomeUrl = OracleParsers.JavaSpecsIndex,
            Parse = OracleParsers.JavaKeywords, MinimumExpected = 50,
        },
        new()
        {
            Code = "java-versions", LangCode = "java", KindLabel = "版", Title = "Java SE の版（Java Language and Virtual Machine Specifications の一覧）",
            Urls = [OracleParsers.JavaSpecsIndex],
            HomeUrl = OracleParsers.JavaSpecsIndex,
            Parse = OracleParsers.JavaVersions, MinimumExpected = 10,
        },
        new()
        {
            Code = "java-jeps", LangCode = "java", KindLabel = "機能", Title = "Java の機能（OpenJDK の JEP 0 = JEP の索引）",
            Urls = ["https://openjdk.org/jeps/0"],
            HomeUrl = "https://openjdk.org/jeps/0",
            Parse = OracleParsers.JavaJeps, MinimumExpected = 200,
        },
        new()
        {
            Code = "plsql-keywords", LangCode = "plsql", KindLabel = "キーワード", Title = "PL/SQL の予約語とキーワード（PL/SQL Language Reference 付録 D）",
            Urls = ["https://docs.oracle.com/en/database/oracle/oracle-database/26/lnpls/plsql-reserved-words-keywords.html"],
            HomeUrl = "https://docs.oracle.com/en/database/oracle/oracle-database/26/lnpls/plsql-reserved-words-keywords.html",
            Parse = OracleParsers.PlSqlKeywords, MinimumExpected = 100,
        },
        new()
        {
            Code = "plsql-changes", LangCode = "plsql", KindLabel = "版と機能", Title = "PL/SQL の新機能（Changes in This Release）",
            Urls = ["https://docs.oracle.com/en/database/oracle/oracle-database/26/lnpls/release-changes.html"],
            HomeUrl = "https://docs.oracle.com/en/database/oracle/oracle-database/26/lnpls/release-changes.html",
            Parse = OracleParsers.PlSqlChanges, MinimumExpected = 3,
        },

        // ───── OSS ─────
        new()
        {
            Code = "py-keywords", LangCode = "python", KindLabel = "キーワード", Title = "Python のキーワードとソフトキーワード（CPython の Lib/keyword.py）",
            Urls = ["https://raw.githubusercontent.com/python/cpython/main/Lib/keyword.py"],
            HomeUrl = "https://docs.python.org/3/reference/lexical_analysis.html#keywords",
            Parse = OssParsers.PythonKeywords, MinimumExpected = 30,
        },
        new()
        {
            Code = "py-versions", LangCode = "python", KindLabel = "版", Title = "Python の版と保守状況（peps.python.org の release-cycle.json）",
            Urls = ["https://peps.python.org/api/release-cycle.json"],
            HomeUrl = "https://devguide.python.org/versions/",
            Parse = OssParsers.PythonVersions, MinimumExpected = 10,
        },
        new()
        {
            Code = "rs-keywords", LangCode = "rust", KindLabel = "キーワード", Title = "Rust のキーワード（The Rust Reference の原典）",
            Urls = ["https://raw.githubusercontent.com/rust-lang/reference/master/src/keywords.md"],
            HomeUrl = "https://doc.rust-lang.org/reference/keywords.html",
            Parse = OssParsers.RustKeywords, MinimumExpected = 40,
        },
        new()
        {
            Code = "rs-versions", LangCode = "rust", KindLabel = "版と機能", Title = "Rust のリリースと言語の変更（rust-lang/rust の RELEASES.md）",
            Urls = ["https://raw.githubusercontent.com/rust-lang/rust/master/RELEASES.md"],
            HomeUrl = "https://github.com/rust-lang/rust/blob/main/RELEASES.md",
            Parse = d => OssParsers.RustVersions(d), MinimumExpected = 50,
        },
        new()
        {
            Code = "go-keywords", LangCode = "go", KindLabel = "キーワード・記号", Title = "Go のキーワードと演算子（The Go Programming Language Specification）",
            Urls = ["https://go.dev/ref/spec"],
            HomeUrl = "https://go.dev/ref/spec",
            Parse = OssParsers.GoKeywords, MinimumExpected = 40,
        },
        new()
        {
            Code = "go-versions", LangCode = "go", KindLabel = "版", Title = "Go のリリース履歴（Release History）",
            Urls = ["https://go.dev/doc/devel/release"],
            HomeUrl = "https://go.dev/doc/devel/release",
            Parse = OssParsers.GoVersions, MinimumExpected = 50,
        },
        new()
        {
            Code = "rb-keywords", LangCode = "ruby", KindLabel = "キーワード", Title = "Ruby のキーワード（ruby/ruby の doc/syntax/keywords.rdoc）",
            Urls = ["https://raw.githubusercontent.com/ruby/ruby/master/doc/syntax/keywords.rdoc"],
            HomeUrl = "https://docs.ruby-lang.org/en/master/syntax/keywords_rdoc.html",
            Parse = OssParsers.RubyKeywords, MinimumExpected = 30,
        },
        new()
        {
            Code = "rb-versions", LangCode = "ruby", KindLabel = "版", Title = "Ruby のリリース（ruby-lang.org の releases.yml）",
            Urls = ["https://raw.githubusercontent.com/ruby/www.ruby-lang.org/master/_data/releases.yml"],
            HomeUrl = "https://www.ruby-lang.org/en/downloads/releases/",
            Parse = OssParsers.RubyVersions, MinimumExpected = 50,
        },
        new()
        {
            Code = "php-keywords", LangCode = "php", KindLabel = "キーワード", Title = "PHP の予約語（PHP マニュアルの原典 appendices/reserved.xml）",
            Urls = ["https://raw.githubusercontent.com/php/doc-en/master/appendices/reserved.xml"],
            HomeUrl = "https://www.php.net/manual/en/reserved.keywords.php",
            Parse = OssParsers.PhpKeywords, MinimumExpected = 50,
        },
        new()
        {
            Code = "php-versions", LangCode = "php", KindLabel = "版", Title = "PHP のリリース（php.net の releases API・PHP 8 系）",
            Urls = ["https://www.php.net/releases/index.php?json&version=8&max=1000"],
            HomeUrl = "https://www.php.net/releases/",
            Parse = OssParsers.PhpVersions, MinimumExpected = 20,
        },
    ];

    public static SourceDefinition Get(string code) =>
        All.FirstOrDefault(s => s.Code == code) ?? throw new ArgumentException($"未知の取得元です: {code}", nameof(code));
}
