using LangGenLab.Core.Catalog;
using LangGenLab.Core.Data;
using LangGenLab.Core.Generation;
using LangGenLab.Core.Lexing;
using LangGenLab.Core.Models;
using LangGenLab.Core.Seed;
using LangGenLab.Core.Sources;

namespace LangGenLab.App;

/// <summary>画面のどこからでも使う部品（DB・生成・定義の読み出し）をまとめて持つ。</summary>
internal sealed class AppServices
{
    private readonly Dictionary<string, LexDefinitions> _lexCache = new(StringComparer.Ordinal);
    private Dictionary<string, Dictionary<string, int>>? _counts;
    private List<Lesson>? _lessons;

    public AppServices(SqlDatabase db)
    {
        Db = db;
        Definitions = new DefinitionRepository(db);
        Catalog = new CatalogRepository(db);
        Tools = new ToolLocator();
        Generation = new GenerationService(Tools, Catalog);
        EnvironmentHistory = new EnvironmentRepository(db);
        Environments = new Core.Environments.EnvironmentManager(Tools, EnvironmentHistory);
    }

    public SqlDatabase Db { get; }
    public DefinitionRepository Definitions { get; }
    public CatalogRepository Catalog { get; }
    public ToolLocator Tools { get; }
    public GenerationService Generation { get; }
    public EnvironmentRepository EnvironmentHistory { get; }
    public Core.Environments.EnvironmentManager Environments { get; }

    /// <summary>実行環境を作成・最新化した。生成の画面はこれを受けてツールを探し直す。</summary>
    public event EventHandler? EnvironmentsChanged;

    public void NotifyEnvironmentsChanged() => EnvironmentsChanged?.Invoke(this, EventArgs.Empty);

    /// <summary>定義が更新された（反映した）ことを知らせる。開いている画面はこれを受けて表示を作り直す。</summary>
    public event EventHandler? DefinitionsChanged;

    /// <summary>起動時の準備: DB と表を作り、言語・取得元・レッスンを入れ、初回なら同梱の初期定義を入れる。</summary>
    public string Prepare()
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Db.EnsureCreated();
        Trace("EnsureCreated", watch);
        // 言語と取得元の説明は、アプリの版で内容が変わったときだけ書き直す（毎回書き直すと低スペックの PC で起動が数秒遅れる）
        var fingerprint = CatalogFingerprint();
        if (Catalog.GetMeta("catalog_fingerprint") != fingerprint)
        {
            Catalog.SyncLanguages(LanguageCatalog.All);
            Catalog.SyncSources(SourceCatalog.All);
            Catalog.SetMeta("catalog_fingerprint", fingerprint);
        }

        Trace("SyncCatalog", watch);
        Catalog.SyncLessons(LessonCatalog.All, LessonCatalog.Version);
        Trace("SyncLessons", watch);
        if (Definitions.HasAnyDefinitions())
        {
            return "";
        }

        var seed = SeedFile.LoadEmbedded();
        if (seed is null)
        {
            return "同梱の初期定義がありません。［定義の更新］で公式ページから取得してください。";
        }

        Definitions.ImportSeed(seed, Environment.UserName);
        Catalog.SetMeta("seed_label", $"同梱の初期定義（{seed.FetchedAt:yyyy-MM-dd} に公式から取得）");
        return $"初回の起動なので、同梱の初期定義（{seed.FetchedAt:yyyy-MM-dd} に公式から取得したもの）を DB に入れました。";
    }

    /// <summary>言語・生成の段・取得元の説明の「指紋」。どれかが変われば値が変わる。</summary>
    public static string CatalogFingerprint()
    {
        var text = new System.Text.StringBuilder();
        foreach (var lang in LanguageCatalog.All)
        {
            text.AppendJoin('|', lang.Code, lang.Name, lang.Summary, lang.GeneratedForm, lang.Runtime, lang.Provider, lang.Paradigm, lang.Typing, lang.OfficialHome).AppendLine();
            foreach (var stage in lang.Pipeline)
            {
                text.AppendJoin('|', stage.Key, stage.Name, stage.Input, stage.Output, stage.Detail).AppendLine();
            }
        }

        foreach (var source in SourceCatalog.All)
        {
            text.AppendJoin('|', source.Code, source.Title, source.KindLabel, source.HomeUrl).AppendLine();
        }

        return UpdateService.Sha256(text.ToString());
    }

    /// <summary>環境変数 LANGGENLAB_TRACE にファイルを指定すると、起動の各段の時間を書き出す（速さの確認用）。</summary>
    public static void Trace(string step, System.Diagnostics.Stopwatch watch)
    {
        var path = Environment.GetEnvironmentVariable("LANGGENLAB_TRACE");
        if (!string.IsNullOrEmpty(path))
        {
            File.AppendAllText(path, $"{DateTime.Now:HH:mm:ss.fff} {step} {watch.ElapsedMilliseconds} ms{Environment.NewLine}");
        }
    }

    public LexDefinitions LexFor(LanguageInfo language)
    {
        if (!_lexCache.TryGetValue(language.Code, out var lex))
        {
            lex = new LexDefinitions(Definitions.GetItems(language.Code), language.Lex.CaseInsensitiveKeywords);
            _lexCache[language.Code] = lex;
        }

        return lex;
    }

    public List<Token> Tokenize(LanguageInfo language, string code) => new GenericLexer(language.Lex, LexFor(language)).Tokenize(code);

    public Dictionary<string, Dictionary<string, int>> ItemCounts => _counts ??= Definitions.GetItemCounts();

    public int CountOf(string langCode, string category) =>
        ItemCounts.TryGetValue(langCode, out var map) && map.TryGetValue(category, out var n) ? n : 0;

    public List<Lesson> Lessons => _lessons ??= Catalog.GetLessons();

    public List<Lesson> LessonsOf(string langCode) => Lessons.Where(l => l.LangCode == langCode).OrderBy(l => l.Seq).ToList();

    public void NotifyDefinitionsChanged()
    {
        _lexCache.Clear();
        _counts = null;
        DefinitionsChanged?.Invoke(this, EventArgs.Empty);
    }
}
