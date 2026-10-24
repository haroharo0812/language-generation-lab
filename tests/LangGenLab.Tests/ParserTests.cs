using LangGenLab.Core.Models;
using LangGenLab.Core.Sources;

namespace LangGenLab.Tests;

/// <summary>2026-10-24 に取得した公式ページの実物で、各パーサーが正しく読めることを確かめる。</summary>
public class ParserTests
{
    private static async Task<IReadOnlyList<SpecRecord>> Run(string code) => await SourceRunner.RunAsync(code);

    private static void HasItem(IReadOnlyList<SpecRecord> records, string category, string term) =>
        Assert.Contains(records, r => r.Kind == RecordKind.Item && r.Category == category && r.Key == term);

    private static SpecRecord Version(IReadOnlyList<SpecRecord> records, string version) =>
        Assert.Single(records, r => r.Kind == RecordKind.Version && r.Key == version);

    [Fact]
    public void AllSourcesHaveUniqueCodesAndKnownLanguages()
    {
        Assert.Equal(SourceCatalog.All.Count, SourceCatalog.All.Select(s => s.Code).Distinct().Count());
        foreach (var source in SourceCatalog.All)
        {
            Assert.NotNull(LangGenLab.Core.Catalog.LanguageCatalog.Find(source.LangCode));
            Assert.StartsWith("https://", source.HomeUrl, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EveryLanguageHasKeywordAndVersionSources()
    {
        foreach (var lang in LangGenLab.Core.Catalog.LanguageCatalog.All)
        {
            Assert.Contains(SourceCatalog.All, s => s.LangCode == lang.Code && s.KindLabel.Contains("キーワード", StringComparison.Ordinal));
            Assert.Contains(SourceCatalog.All, s => s.LangCode == lang.Code && s.KindLabel.Contains('版'));
        }
    }

    [Theory]
    [MemberData(nameof(SourceCodes))]
    public async Task EverySourceReadsAtLeastItsMinimum(string code)
    {
        var records = await Run(code);
        var source = SourceCatalog.Get(code);
        Assert.True(records.Count >= source.MinimumExpected, $"{code}: {records.Count} 件（最低 {source.MinimumExpected} 件）");
        Assert.All(records, r => Assert.Equal(source.LangCode, r.LangCode));
        Assert.All(records, r => Assert.False(string.IsNullOrWhiteSpace(r.Key)));
        Assert.Equal(records.Count, records.Select(r => r.Kind + "|" + r.Identity).Distinct().Count());
    }

    public static TheoryData<string> SourceCodes()
    {
        var data = new TheoryData<string>();
        foreach (var source in SourceCatalog.All)
        {
            data.Add(source.Code);
        }

        return data;
    }

    [Fact]
    public async Task CSharpKeywordsSplitReservedAndContextual()
    {
        var r = await Run("cs-keywords");
        HasItem(r, SpecCategory.Reserved, "abstract");
        HasItem(r, SpecCategory.Reserved, "while");
        HasItem(r, SpecCategory.Contextual, "var");
        HasItem(r, SpecCategory.Contextual, "record");
        Assert.DoesNotContain(r, x => x.Category == SpecCategory.Reserved && x.Key == "var");
        var abstractItem = r.First(x => x.Key == "abstract");
        Assert.Equal("https://learn.microsoft.com/dotnet/csharp/language-reference/keywords/abstract", abstractItem.DocUrl);
        var asItem = r.First(x => x.Key == "as");
        Assert.Equal("https://learn.microsoft.com/dotnet/csharp/language-reference/operators/type-testing-and-cast#the-as-operator", asItem.DocUrl);
    }

    [Fact]
    public async Task CSharpOperatorsCarryPrecedence()
    {
        var r = await Run("cs-operators");
        var mul = r.First(x => x.Key == "x * y");
        var add = r.First(x => x.Key == "x + y");
        Assert.Contains("Multiplicative", mul.Value, StringComparison.Ordinal);
        Assert.Contains("Additive", add.Value, StringComparison.Ordinal);
        Assert.Contains(r, x => x.Key == "x - y");
        Assert.Contains(r, x => x.Key == "x ?? y");
        Assert.Contains(r, x => x.Key == "+x");
        Assert.Contains(r, x => x.Key == "x || y");
    }

    [Fact]
    public async Task CSharpVersionsAndFeatures()
    {
        var r = await Run("cs-versions");
        Assert.Contains(".NET 10", Version(r, "14.0").Detail, StringComparison.Ordinal);
        Version(r, "1.0");
        Assert.Contains(r, x => x.Kind == RecordKind.Feature && x.Category == "14.0" && x.Key == "Extension methods and properties");
        Assert.Contains(r, x => x.Kind == RecordKind.Feature && x.Category == "13.0" && x.Key == "Implicit indexer access in object initializers");
    }

    [Fact]
    public async Task VisualBasic()
    {
        var k = await Run("vb-keywords");
        HasItem(k, SpecCategory.Reserved, "AddHandler");
        HasItem(k, SpecCategory.Contextual, "Aggregate");
        var v = await Run("vb-versions");
        Assert.Equal("Visual Studio 2026", Version(v, "17.13").Detail);
        Assert.Contains(v, x => x.Kind == RecordKind.Feature && x.Category == "15.5" && x.Key == "Non-trailing named arguments");
        Assert.Contains(v, x => x.Kind == RecordKind.Feature && x.Category.Contains("2003", StringComparison.Ordinal) && x.Key == "Bit-shift operators");
    }

    [Fact]
    public async Task FSharp()
    {
        var k = await Run("fs-keywords");
        HasItem(k, SpecCategory.Reserved, "abstract");
        HasItem(k, SpecCategory.Reserved, "asr");
        HasItem(k, SpecCategory.Future, "tailcall");
        HasItem(k, SpecCategory.Released, "method");
        HasItem(k, SpecCategory.Reserved, "yield!");
        var v = await Run("fs-versions");
        Assert.Equal("https://learn.microsoft.com/dotnet/fsharp/whats-new/fsharp-10", Version(v, "10").DocUrl);
        Version(v, "4.5");
    }

    [Fact]
    public async Task TypeScriptClassifiesByCompilerKindRanges()
    {
        var k = await Run("ts-keywords");
        HasItem(k, SpecCategory.Reserved, "break");
        HasItem(k, SpecCategory.Reserved, "with");
        HasItem(k, SpecCategory.Future, "implements");
        HasItem(k, SpecCategory.Future, "yield");
        HasItem(k, SpecCategory.Contextual, "type");
        HasItem(k, SpecCategory.Contextual, "satisfies");
        HasItem(k, SpecCategory.Operator, "=>");
        HasItem(k, SpecCategory.Operator, "?.");
        var v = await Run("ts-versions");
        Assert.Equal("安定版", Version(v, "7.0.2").Channel);
        Assert.Equal("2026-08-20", Version(v, "7.0.2").Value);
        Assert.Equal("プレビュー", Version(v, "7.1-beta").Channel);
        Assert.DoesNotContain(v, x => x.Key.Contains("vscode", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PowerShell()
    {
        var k = await Run("ps-keywords");
        HasItem(k, SpecCategory.Reserved, "begin");
        HasItem(k, SpecCategory.Reserved, "clean");
        HasItem(k, SpecCategory.Future, "define");
        HasItem(k, SpecCategory.Contextual, "workflow");
        Assert.Equal("7.6", LangGenLab.Core.Sources.Parsers.MicrosoftParsers.PowerShellDocsSeries(FixtureFetcher.Fixture("ps_meta.txt")));
        var v = await Run("ps-versions");
        Assert.Equal("LTS", Version(v, "7.6.8").Channel);
        Assert.Contains(v, x => x.Kind == RecordKind.Version && x.Channel == "プレビュー");
    }

    [Fact]
    public async Task JavaFindsLatestJlsAndKeywords()
    {
        Assert.Equal(27, LangGenLab.Core.Sources.Parsers.OracleParsers.LatestJlsVersion(FixtureFetcher.Fixture("java_specs.txt")));
        var k = await Run("java-keywords");
        HasItem(k, SpecCategory.Reserved, "abstract");
        HasItem(k, SpecCategory.Reserved, "_");
        HasItem(k, SpecCategory.Reserved, "strictfp");
        HasItem(k, SpecCategory.Contextual, "permits");
        HasItem(k, SpecCategory.Contextual, "non-sealed");
        HasItem(k, SpecCategory.Contextual, "when");
        Assert.Equal(51, k.Count(x => x.Category == SpecCategory.Reserved));
        Assert.Equal(17, k.Count(x => x.Category == SpecCategory.Contextual));
        var v = await Run("java-versions");
        Version(v, "27");
        Version(v, "8");
        var j = await Run("java-jeps");
        Assert.Contains(j, x => x.Category == "25" && x.Key == "JEP 521: Generational Shenandoah");
        Assert.Contains(j, x => x.Category == "28" && x.Key.EndsWith("（Targeted）", StringComparison.Ordinal));
    }

    [Fact]
    public async Task PlSql()
    {
        var k = await Run("plsql-keywords");
        HasItem(k, SpecCategory.Reserved, "BEGIN");
        HasItem(k, SpecCategory.Reserved, "SUBTYPE");
        HasItem(k, SpecCategory.Contextual, "BULK");
        HasItem(k, SpecCategory.Contextual, "A");
        var c = await Run("plsql-changes");
        Version(c, "26ai");
        Assert.Contains(c, x => x.Kind == RecordKind.Feature && x.Key == "SQL BOOLEAN Data Type");
        Assert.DoesNotContain(c, x => x.Key.StartsWith("Deprecated", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Python()
    {
        var k = await Run("py-keywords");
        HasItem(k, SpecCategory.Reserved, "await");
        HasItem(k, SpecCategory.Reserved, "None");
        HasItem(k, SpecCategory.Contextual, "lazy");
        HasItem(k, SpecCategory.Contextual, "match");
        Assert.Equal(35, k.Count(x => x.Category == SpecCategory.Reserved));
        var v = await Run("py-versions");
        var p314 = Version(v, "3.14");
        Assert.Equal("2025-10-07", p314.Value);
        Assert.Equal("保守（バグ修正）", p314.Channel);
        Assert.Equal("https://peps.python.org/pep-0745/", p314.DocUrl);
    }

    [Fact]
    public async Task Rust()
    {
        var k = await Run("rs-keywords");
        HasItem(k, SpecCategory.Reserved, "self");
        HasItem(k, SpecCategory.Reserved, "Self");
        HasItem(k, SpecCategory.Future, "gen");
        HasItem(k, SpecCategory.Contextual, "macro_rules");
        var v = await Run("rs-versions");
        Assert.Equal("2026-10-01", Version(v, "1.99.0").Value);
        Assert.Equal("修正版", Version(v, "1.99.1").Channel);
        Assert.Contains(v, x => x.Kind == RecordKind.Feature && x.Category == "1.99.0" && x.Key == "Stabilize C-variadic function definitions");
        Assert.DoesNotContain(v, x => x.Kind == RecordKind.Feature && x.Key.Contains("riscv64", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Go()
    {
        var k = await Run("go-keywords");
        Assert.Equal(25, k.Count(x => x.Category == SpecCategory.Reserved));
        HasItem(k, SpecCategory.Operator, ":=");
        HasItem(k, SpecCategory.Operator, "&^=");
        Assert.Contains("go1.27", k.First(x => x.Key == "func").Value, StringComparison.Ordinal);
        var v = await Run("go-versions");
        Assert.Equal("2026-08-19", Version(v, "1.27.0").Value);
        Assert.Equal("修正版", Version(v, "1.27.1").Channel);
        Assert.Equal("安定版", Version(v, "1").Channel);
    }

    [Fact]
    public async Task Ruby()
    {
        var k = await Run("rb-keywords");
        HasItem(k, SpecCategory.Reserved, "__ENCODING__");
        HasItem(k, SpecCategory.Reserved, "defined?");
        HasItem(k, SpecCategory.Reserved, "BEGIN");
        Assert.DoesNotContain("{", k.First(x => x.Key == "alias").Value, StringComparison.Ordinal);
        var v = await Run("rb-versions");
        var preview = Version(v, "4.1.0-preview1");
        Assert.Equal("プレビュー", preview.Channel);
        Assert.Equal("2026-10-12", preview.Value);
    }

    [Fact]
    public async Task Php()
    {
        var k = await Run("php-keywords");
        HasItem(k, SpecCategory.Reserved, "abstract");
        HasItem(k, SpecCategory.Reserved, "__halt_compiler");
        HasItem(k, SpecCategory.Reserved, "__CLASS__");
        HasItem(k, SpecCategory.Future, "resource");
        var v = await Run("php-versions");
        var latest = Version(v, "8.5.12");
        Assert.Equal("2026-10-21", latest.Value);
        Assert.Equal("セキュリティ修正", latest.Channel);
    }
}
