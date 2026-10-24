using LangGenLab.Core.Catalog;
using LangGenLab.Core.Data;
using LangGenLab.Core.Models;
using LangGenLab.Core.Seed;
using LangGenLab.Core.Sources;

namespace LangGenLab.Tests;

/// <summary>テスト用の DB（LangGenLabTestDb）を、テストの最初に作り直して使う。本物の SQL Server Express を使う。</summary>
public sealed class DatabaseFixture : IDisposable
{
    public DatabaseFixture()
    {
        Db = new SqlDatabase(AppConfig.DefaultConnectionString.Replace("Database=LangGenLabDb", "Database=LangGenLabTestDb", StringComparison.Ordinal));
        Db.DropDatabase();
        Db.EnsureCreated();
        new CatalogRepository(Db).SyncSources(SourceCatalog.All);
        new CatalogRepository(Db).SyncLanguages(LanguageCatalog.All);
    }

    public SqlDatabase Db { get; }

    public void Dispose() => Db.DropDatabase();
}

[CollectionDefinition("db", DisableParallelization = true)]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>
{
}

/// <summary>取得 → 差分 → 反映 → 履歴 の流れを、本物の DB と保存済みの公式ページ（Fixtures）で確かめる。</summary>
[Collection("db")]
public class DatabaseTests
{
    private readonly DatabaseFixture _fixture;

    public DatabaseTests(DatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    private DefinitionRepository Repo => new(_fixture.Db);

    private void Reset()
    {
        using var connection = _fixture.Db.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM dbo.m_spec_item; DELETE FROM dbo.m_version; DELETE FROM dbo.m_feature; DELETE FROM dbo.t_diff; DELETE FROM dbo.t_fetch_result; DELETE FROM dbo.t_fetch_run; DELETE FROM dbo.t_change_history; DELETE FROM dbo.t_generation_cache;";
        command.ExecuteNonQuery();
    }

    [Fact]
    public async Task FetchDiffApplyThenSecondFetchHasNoDiff()
    {
        Reset();
        var service = new UpdateService(Repo, new FixtureFetcher());
        var first = await service.FetchAsync(SourceCatalog.All, "test", null, CancellationToken.None);
        Assert.Equal(26, first.Ok);
        Assert.Equal(0, first.Fail);
        Assert.True(first.DiffCount > 2500, $"差分 {first.DiffCount} 件");

        // STEP 1 だけでは定義は変わらない
        Assert.Equal(0, Repo.GetSummary().ItemCount);

        var ids = Repo.GetDiffs(first.RunId).Select(d => d.Id).ToList();
        var applied = service.Apply(ids, "test");
        Assert.Equal(first.DiffCount, applied);
        var summary = Repo.GetSummary();
        Assert.True(summary.ItemCount > 1000);
        Assert.True(summary.VersionCount > 500);
        Assert.Equal(applied, Repo.GetHistory(limit: 100000).Count);

        // 同じものを 2 回反映しても、何も起きない
        Assert.Equal(0, service.Apply(ids, "test"));

        var second = await service.FetchAsync(SourceCatalog.All, "test", null, CancellationToken.None);
        Assert.Equal(0, second.DiffCount);
        Assert.All(second.Results, r => Assert.False(r.ContentChanged));
        Assert.Equal(0, Repo.GetSummary().PendingDiffCount);
    }

    [Fact]
    public async Task KeywordAddedRemovedMovedAndVersionChangedAreDetected()
    {
        Reset();
        var source = SourceCatalog.Get("py-keywords");
        var versions = SourceCatalog.Get("py-versions");
        var service = new UpdateService(Repo, new FixtureFetcher());
        var first = await service.FetchAsync([source, versions], "test", null, CancellationToken.None);
        service.Apply(Repo.GetDiffs(first.RunId).Select(d => d.Id), "test");

        // 公式の keyword.py が変わったと仮定する: lazy を削除、type を予約語へ昇格、新しいソフトキーワード 'unless' を追加
        var changed = FixtureFetcher.Fixture("py_kw.txt")
            .Replace("    'lazy',\n", "", StringComparison.Ordinal)
            .Replace("    'type'\n]", "    'unless'\n]", StringComparison.Ordinal)
            .Replace("    'yield'\n]", "    'yield',\n    'type'\n]", StringComparison.Ordinal);
        var cycle = FixtureFetcher.Fixture("py_cycle.txt").Replace("\"status\": \"security\",\n    \"first_release\": \"2024-10-07\"", "\"status\": \"end-of-life\",\n    \"first_release\": \"2024-10-07\"", StringComparison.Ordinal);
        var fetcher = new ReplacingFetcher(new Dictionary<string, string> { ["Lib/keyword.py"] = changed, ["release-cycle.json"] = cycle });
        var second = await new UpdateService(Repo, fetcher).FetchAsync([source, versions], "test", null, CancellationToken.None);
        var diffs = Repo.GetDiffs(second.RunId);

        Assert.Contains(diffs, d => d.ChangeType == ChangeType.Removed && d.Key == "lazy");
        Assert.Contains(diffs, d => d.ChangeType == ChangeType.Added && d.Key == "unless" && d.Category == SpecCategory.Contextual);
        Assert.Contains(diffs, d => d.ChangeType == ChangeType.Moved && d.Key == "type" && d.OldCategory == SpecCategory.Contextual && d.Category == SpecCategory.Reserved);
        Assert.Contains(diffs, d => d.ChangeType == ChangeType.Changed && d.Kind == RecordKind.Version && d.Key == "3.13" && d.NewValue.Contains("サポート終了", StringComparison.Ordinal));
        Assert.Equal(4, diffs.Count);

        Assert.Equal(4, Repo.Apply(diffs.Select(d => d.Id), "test"));
        var items = Repo.GetItems("python");
        Assert.DoesNotContain(items, i => i.Term == "lazy");
        Assert.Contains(items, i => i.Term == "type" && i.Category == SpecCategory.Reserved);
        Assert.Contains(items, i => i.Term == "unless");
        Assert.Equal("サポート終了", Repo.GetVersions("python").Single(v => v.Version == "3.13").Channel);
        var history = Repo.GetHistory("python");
        Assert.Contains(history, h => h.ChangeType == ChangeType.Moved && h.Category == SpecCategory.Contextual + " → " + SpecCategory.Reserved);
    }

    [Fact]
    public async Task BrokenPageDoesNotDeleteDefinitions()
    {
        Reset();
        var source = SourceCatalog.Get("cs-keywords");
        var service = new UpdateService(Repo, new FixtureFetcher());
        var first = await service.FetchAsync([source], "test", null, CancellationToken.None);
        service.Apply(Repo.GetDiffs(first.RunId).Select(d => d.Id), "test");
        var before = Repo.GetItems("csharp").Count;

        // 公式ページの模様替えで、キーワードの一覧が 3 つしか読めなくなったと仮定する
        var broken = "# C# keywords\n[`abstract`](abstract.md)\n## Contextual keywords\n[`var`](var.md)\n[`record`](record.md)\n";
        var second = await new UpdateService(Repo, new ReplacingFetcher(new Dictionary<string, string> { ["keywords/index.md"] = broken })).FetchAsync([source], "test", null, CancellationToken.None);
        Assert.False(second.Results.Single().Success);
        var diffs = Repo.GetDiffs(second.RunId);
        Assert.All(diffs.Where(d => d.ChangeType == ChangeType.Removed), d => Assert.NotEqual("", d.BlockedReason));
        Assert.Equal(0, Repo.Apply(diffs.Select(d => d.Id), "test"));
        Assert.Equal(before, Repo.GetItems("csharp").Count);
    }

    [Fact]
    public async Task FailedSourceIsRecordedAndOthersContinue()
    {
        Reset();
        var sources = new[] { SourceCatalog.Get("go-keywords"), SourceCatalog.Get("rb-keywords") };
        var fetcher = new FailingFetcher("go.dev/ref/spec");
        var outcome = await new UpdateService(Repo, fetcher).FetchAsync(sources, "test", null, CancellationToken.None);
        Assert.Equal(1, outcome.Ok);
        Assert.Equal(1, outcome.Fail);
        var go = Repo.GetSourceStatuses().Single(s => s.Code == "go-keywords");
        Assert.False(go.LastSuccess);
        Assert.Contains("503", go.LastMessage, StringComparison.Ordinal);
        Assert.Equal(1, Repo.GetSummary().LastRunFailCount);
    }

    [Fact]
    public void EmbeddedSeedImportsAndCoversEverySource()
    {
        Reset();
        var seed = SeedFile.LoadEmbedded();
        Assert.NotNull(seed);
        foreach (var source in SourceCatalog.All)
        {
            Assert.True(seed!.Records.Count(r => r.Source == source.Code) >= source.MinimumExpected, source.Code);
        }

        Repo.ImportSeed(seed!, "test");
        var summary = Repo.GetSummary();
        Assert.Equal(12, summary.LanguageCount);
        Assert.Equal(seed!.Records.Count(r => r.Kind == "Item"), summary.ItemCount);
        Assert.Equal(26, Repo.GetHistory().Count(h => h.ChangeType == ChangeType.Initial));
    }

    [Fact]
    public void LessonsAndCacheRoundTrip()
    {
        var catalog = new CatalogRepository(_fixture.Db);
        Assert.True(catalog.SyncLessons(LessonCatalog.All, "test-1"));
        Assert.False(catalog.SyncLessons(LessonCatalog.All, "test-1"));
        var lessons = catalog.GetLessons();
        Assert.Equal(LessonCatalog.All.Count, lessons.Count);
        var original = LessonCatalog.All.First(l => l.Id == "python-04-func");
        var loaded = lessons.Single(l => l.Id == original.Id);
        Assert.Equal(original.Code, loaded.Code);
        Assert.Equal(original.LineNotes, loaded.LineNotes);
        Assert.Equal(original.Points, loaded.Points);

        catalog.PutCachedGeneration(new string('a', 64), "csharp", "Roslyn", "5.9", 10, "{\"LangCode\":\"csharp\"}");
        Assert.Equal("{\"LangCode\":\"csharp\"}", catalog.GetCachedGeneration(new string('a', 64)));
        Assert.Null(catalog.GetCachedGeneration(new string('b', 64)));
    }

    private sealed class ReplacingFetcher : IPageFetcher
    {
        private readonly Dictionary<string, string> _replacements;
        private readonly FixtureFetcher _inner = new();

        public ReplacingFetcher(Dictionary<string, string> replacements)
        {
            _replacements = replacements;
        }

        public Task<FetchedDocument> GetAsync(string url, CancellationToken cancellationToken)
        {
            var hit = _replacements.FirstOrDefault(r => url.Contains(r.Key, StringComparison.Ordinal));
            return hit.Key is null ? _inner.GetAsync(url, cancellationToken) : Task.FromResult(new FetchedDocument(url, hit.Value, 200));
        }
    }

    private sealed class FailingFetcher : IPageFetcher
    {
        private readonly string _failing;
        private readonly FixtureFetcher _inner = new();

        public FailingFetcher(string failing)
        {
            _failing = failing;
        }

        public Task<FetchedDocument> GetAsync(string url, CancellationToken cancellationToken) =>
            url.Contains(_failing, StringComparison.Ordinal)
                ? throw new HttpRequestException("HTTP 503 Service Unavailable（" + url + "）", null, System.Net.HttpStatusCode.ServiceUnavailable)
                : _inner.GetAsync(url, cancellationToken);
    }
}
