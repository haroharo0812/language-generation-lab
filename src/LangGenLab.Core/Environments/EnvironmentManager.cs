using LangGenLab.Core.Data;
using LangGenLab.Core.Generation;

namespace LangGenLab.Core.Environments;

/// <summary>作成・最新化 1 回の結果。</summary>
public sealed record InstallOutcome(RuntimeDefinition Definition, string Action, string OldVersion, RuntimeManifest? Manifest, bool Skipped, string Message);

/// <summary>
/// 実行環境の一覧・状態の確認・作成（未導入のとき）・最新化（導入済みのとき）をまとめる。
/// 入れる先はこのアプリ専用のフォルダーだけで、PC に入っている版はそのまま残す（アプリは専用の版を優先して使う）。
/// </summary>
public sealed class EnvironmentManager
{
    private readonly ToolLocator _tools;
    private readonly EnvironmentRepository? _history;
    private readonly Dictionary<string, (RuntimeRelease? Release, string Error, bool Preview, DateTime At)> _latest = new(StringComparer.Ordinal);

    public EnvironmentManager(ToolLocator tools, EnvironmentRepository? history)
    {
        _tools = tools;
        _history = history;
    }

    /// <summary>扱う実行環境（画面の並び順）。</summary>
    public static IReadOnlyList<RuntimeDefinition> All { get; } =
    [
        new DotNetSdkRuntime(),
        new JdkRuntime(),
        new PythonRuntime(),
        new PowerShellRuntime(),
        new NodeRuntime(),
        new TypeScriptRuntime(),
        new GoRuntime(),
        new RustRuntime(),
        new RubyRuntime(),
        new PhpRuntime(),
        new OracleRuntime(),
    ];

    public static RuntimeDefinition Find(string key) =>
        All.FirstOrDefault(r => string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException($"実行環境 {key} はありません。使えるもの: {string.Join(", ", All.Select(r => r.Key))}");

    /// <summary>その言語の本物の生成に使う実行環境（TypeScript は Node.js と tsc の 2 つ）。</summary>
    public static IEnumerable<RuntimeDefinition> ForLanguage(string langCode) => All.Where(r => r.Languages.Contains(langCode, StringComparer.Ordinal));

    public string ToolsRoot => _tools.ToolsRoot;

    /// <summary>全部の状態。checkLatest のときは公式の配布元にも最新版を聞く（ネットにつながる）。</summary>
    public async Task<List<RuntimeStatus>> GetStatusesAsync(bool checkLatest, bool preview, IProgress<RuntimeProgress>? progress, CancellationToken ct)
    {
        var list = new List<RuntimeStatus>();
        foreach (var definition in All)
        {
            ct.ThrowIfCancellationRequested();
            progress?.Report(new RuntimeProgress($"{definition.Title} の状態を確かめています…", (double)list.Count / All.Count));
            list.Add(await GetStatusAsync(definition, checkLatest, preview, ct).ConfigureAwait(false));
        }

        progress?.Report(new RuntimeProgress(checkLatest ? "最新版の確認が終わりました。" : "状態を読み込みました。", 1));
        return list;
    }

    public async Task<RuntimeStatus> GetStatusAsync(RuntimeDefinition definition, bool checkLatest, bool preview, CancellationToken ct)
    {
        var system = await definition.GetSystemAsync(_tools, ct).ConfigureAwait(false);
        RuntimeRelease? latest = null;
        var error = "";
        if (checkLatest)
        {
            (latest, error) = await LatestAsync(definition, preview, ct).ConfigureAwait(false);
        }
        else if (_latest.TryGetValue(definition.Key, out var known) && known.Preview == preview)
        {
            (latest, error) = (known.Release, known.Error);
        }

        return new RuntimeStatus
        {
            Definition = definition,
            SystemVersion = system.Found ? system.Version : null,
            SystemPath = system.Found ? system.Path : system.Note,
            Managed = definition.LoadManaged(_tools.ToolsRoot),
            Latest = latest,
            LatestError = error,
        };
    }

    private async Task<(RuntimeRelease? Release, string Error)> LatestAsync(RuntimeDefinition definition, bool preview, CancellationToken ct)
    {
        try
        {
            using var downloader = new Downloader();
            var release = await definition.GetLatestAsync(downloader, preview && definition.SupportsPreview, ct).ConfigureAwait(false);
            _latest[definition.Key] = (release, "", preview, DateTime.Now);
            return (release, "");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or InvalidDataException or System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException)
        {
            if (ct.IsCancellationRequested)
            {
                throw;
            }

            _latest[definition.Key] = (null, ex.Message, preview, DateTime.Now);
            return (null, ex.Message);
        }
    }

    /// <summary>
    /// 作成（未導入のとき）か最新化（導入済みで公式の版のほうが新しいとき）をする。すでに最新なら何もしない（force で入れ直す）。
    /// 結果は DB の t_environment_history に記録する。
    /// </summary>
    public async Task<InstallOutcome> InstallAsync(RuntimeDefinition definition, bool preview, bool force, IProgress<RuntimeProgress>? progress, CancellationToken ct, string? runBy = null)
    {
        runBy ??= Environment.UserDomainName + "\\" + Environment.UserName;
        var status = await GetStatusAsync(definition, checkLatest: false, preview, ct).ConfigureAwait(false);
        var oldVersion = status.InUseVersion ?? "";
        var action = status.IsInstalled ? "最新化" : "作成";

        if (definition.Requires is { } required && Find(required).LoadManaged(_tools.ToolsRoot) is null && !(await Find(required).GetSystemAsync(_tools, ct).ConfigureAwait(false)).Found)
        {
            throw new InvalidOperationException($"{definition.Title} を入れるには、先に {Find(required).Title} が必要です。");
        }

        progress?.Report(new RuntimeProgress($"{definition.Provider} で最新版を調べています…"));
        using var downloader = new Downloader();
        var release = await definition.GetLatestAsync(downloader, preview && definition.SupportsPreview, ct).ConfigureAwait(false);
        _latest[definition.Key] = (release, "", preview, DateTime.Now);
        progress?.Report(new RuntimeProgress($"公式の最新版: {release.Version}{(release.IsPreview ? "（プレビュー）" : "")}（{release.SourceUrl}）"));

        // アプリ専用の版がすでに最新なら入れ直さない。PC の版が最新でも、アプリ専用を作る指示なら作る
        if (!force && status.Managed is { } managed && !definition.IsNewer(release.Version, managed.Version))
        {
            var message = $"{definition.Title} はすでに最新です（{managed.Version}）。";
            progress?.Report(new RuntimeProgress(message, 1));
            return new InstallOutcome(definition, "確認", oldVersion, managed, Skipped: true, message);
        }

        if (!force && status.Managed is null && status.SystemVersion is { } pcVersion && !definition.IsNewer(release.Version, pcVersion))
        {
            var message = $"PC に入っている {definition.Title} {pcVersion} が最新です。アプリはこれを使います（入れ直すときは「入れ直す」）。";
            progress?.Report(new RuntimeProgress(message, 1));
            return new InstallOutcome(definition, "確認", oldVersion, null, Skipped: true, message);
        }

        var log = new System.Text.StringBuilder();
        var both = new FanOut(progress, log);
        var id = _history?.Start(definition.Key, definition.Title, action, oldVersion, release.Version, release.IsPreview, release.DownloadUrl, release.Hash, runBy) ?? 0;
        try
        {
            var ctx = new InstallContext(downloader, _tools.ToolsRoot, _tools, both, ct);
            var manifest = await definition.InstallAsync(ctx, release).ConfigureAwait(false);
            _tools.ForgetAll();
            var message = $"{definition.Title} を{action}しました: {(oldVersion.Length > 0 ? oldVersion + " → " : "")}{manifest.Version}";
            both.Report(new RuntimeProgress(message, 1));
            _history?.Finish(id, "成功", manifest.Version, manifest.Root, log.ToString());
            return new InstallOutcome(definition, action, oldVersion, manifest, Skipped: false, message);
        }
        catch (OperationCanceledException)
        {
            _history?.Finish(id, "中止", release.Version, "", log + "利用者が中止しました。");
            throw;
        }
        catch (Exception ex)
        {
            _history?.Finish(id, "失敗", release.Version, "", log + ex.Message);
            throw;
        }
    }

    /// <summary>同じ進み具合を画面に渡し、ダウンロード中の途中経過を除いて記録にも書く（その場で書くので順番が崩れない）。</summary>
    private sealed class FanOut(IProgress<RuntimeProgress>? screen, System.Text.StringBuilder log) : IProgress<RuntimeProgress>
    {
        public void Report(RuntimeProgress value)
        {
            screen?.Report(value);
            if (!value.Transient)
            {
                lock (log)
                {
                    log.AppendLine(DateTime.Now.ToString("HH:mm:ss ") + value.Message);
                }
            }
        }
    }
}
