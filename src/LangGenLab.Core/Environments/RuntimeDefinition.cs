using LangGenLab.Core.Generation;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Environments;

/// <summary>導入・最新化のときに使う道具一式。</summary>
public sealed record InstallContext(Downloader Downloader, string ToolsRoot, ToolLocator Tools, IProgress<RuntimeProgress>? Progress, CancellationToken Cancellation)
{
    public void Report(string message, double? fraction = null) => Progress?.Report(new RuntimeProgress(message, fraction));
}

/// <summary>
/// 言語の実行環境 1 つ（.NET SDK・JDK・Python など）。
/// 公式の配布元から最新版を調べ、ダウンロードしてハッシュを照合し、このアプリ専用のフォルダー
/// （%LOCALAPPDATA%\LangGenLab\tools\&lt;key&gt;）に入れる。PC 全体の設定（PATH・レジストリ）は変えない。
/// </summary>
public abstract class RuntimeDefinition
{
    public abstract string Key { get; }
    public abstract string Title { get; }

    /// <summary>この実行環境で本物を生成できる言語（LanguageCatalog のコード）。</summary>
    public abstract string[] Languages { get; }

    public abstract string Provider { get; }
    public abstract string HomeUrl { get; }

    /// <summary>ダウンロードと展開後の大きさの目安（低スペックの PC で、入れる前に判断できるように）。</summary>
    public abstract string SizeNote { get; }

    /// <summary>PC に入っている版を調べるときのツール名（ToolLocator の名前）。</summary>
    public abstract string SystemTool { get; }

    public virtual bool SupportsPreview => false;

    /// <summary>版ごとのフォルダーを置く場所。既定は tools\&lt;key&gt;。記録（current.json）は常に tools\&lt;key&gt; に置く。</summary>
    public virtual string InstallBase(string toolsRoot) => Path.Combine(toolsRoot, Key);

    /// <summary>導入の前に必要なもの（Node.js が無いと TypeScript は入れられない など）。空なら無し。</summary>
    public virtual string? Requires => null;

    public abstract Task<RuntimeRelease> GetLatestAsync(Downloader downloader, bool preview, CancellationToken ct);

    /// <summary>このアプリ専用に入れた版（無ければ null）。</summary>
    public virtual RuntimeManifest? LoadManaged(string toolsRoot) => RuntimeManifest.Load(toolsRoot, Key);

    /// <summary>PC に入っている版（このアプリ専用のものは見ない）。無ければ Found = false。</summary>
    public virtual Task<ToolInfo> GetSystemAsync(ToolLocator tools, CancellationToken ct) => tools.GetSystemAsync(SystemTool, ct);

    /// <summary>
    /// 入れる（未導入なら作成、導入済みなら最新化）。既定は「アーカイブをダウンロード → ハッシュ照合 → 展開 → 古い版を消す」。
    /// 途中で失敗したら、それまで使っていた版はそのまま残す。
    /// </summary>
    public virtual async Task<RuntimeManifest> InstallAsync(InstallContext ctx, RuntimeRelease release)
    {
        var baseDir = InstallBase(ctx.ToolsRoot);
        var archive = Path.Combine(baseDir, "_download", release.FileName.Length > 0 ? release.FileName : Path.GetFileName(new Uri(release.DownloadUrl).LocalPath));
        ctx.Report($"{Title} {release.Version} をダウンロードします: {release.DownloadUrl}");
        await ctx.Downloader.DownloadAsync(release.DownloadUrl, archive, ctx.Progress, ctx.Cancellation).ConfigureAwait(false);
        if (release.Hash.Length > 0)
        {
            ctx.Report($"{release.HashAlgorithm} を公式の値と照合しています…");
            await Downloader.VerifyAsync(archive, release.HashAlgorithm, release.Hash, ctx.Cancellation).ConfigureAwait(false);
            ctx.Report($"{release.HashAlgorithm} が公式の値と一致しました。");
        }

        var target = Path.Combine(baseDir, SafeName(release.Version));
        ctx.Report("展開しています（低スペックの PC では数分かかることがあります）…");
        var root = await Downloader.ExtractAsync(archive, target + ".tmp", ctx.Cancellation).ConfigureAwait(false);
        if (Directory.Exists(target))
        {
            Directory.Delete(target, recursive: true);
        }

        Directory.Move(target + ".tmp", target);
        root = root.Replace(target + ".tmp", target, StringComparison.OrdinalIgnoreCase);
        TryDelete(archive);

        var manifest = new RuntimeManifest
        {
            Key = Key,
            Version = release.Version,
            Root = root,
            InstalledAt = DateTime.Now,
            DownloadUrl = release.DownloadUrl,
            Hash = release.Hash,
            IsPreview = release.IsPreview,
        };
        await AfterInstallAsync(ctx, manifest).ConfigureAwait(false);
        manifest.Save(ctx.ToolsRoot);
        RemoveOtherVersions(baseDir, target);
        return manifest;
    }

    /// <summary>入れた後の確認や準備（実行ファイルがあるか、補助の設定など）。</summary>
    protected virtual Task AfterInstallAsync(InstallContext ctx, RuntimeManifest manifest) => Task.CompletedTask;

    /// <summary>候補の版が、いまの版より新しいか。</summary>
    public virtual bool IsNewer(string candidate, string current) => VersionOrder.CompareNumbers(Normalize(candidate), Normalize(current)) > 0;

    protected virtual string Normalize(string version) => version.TrimStart('v', 'V');

    protected static string SafeName(string version) => string.Concat(version.Select(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_' ? c : '_'));

    /// <summary>新しい版を入れたら、古い版のフォルダーは消す（容量の小さい PC のため）。使用中で消せなければ次回に回す。</summary>
    protected static void RemoveOtherVersions(string baseDir, string keep)
    {
        foreach (var dir in Directory.GetDirectories(baseDir))
        {
            var name = Path.GetFileName(dir);
            if (string.Equals(dir, keep, StringComparison.OrdinalIgnoreCase) || name.StartsWith('_'))
            {
                continue;
            }

            try
            {
                Directory.Delete(dir, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    protected static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>入れた実行ファイルが本当に動くかを、版の表示で確かめる。</summary>
    protected static async Task<string> CheckRunsAsync(InstallContext ctx, string exe, params string[] args)
    {
        if (!File.Exists(exe))
        {
            throw new InvalidOperationException("入れたはずの実行ファイルが見つかりません: " + exe);
        }

        var result = await ProcessRunner.RunAsync(exe, args, Path.GetDirectoryName(exe)!, TimeSpan.FromMinutes(2), ctx.Cancellation).ConfigureAwait(false);
        var text = result.Combined.Split('\n')[0].Trim();
        ctx.Report($"動作確認: {Path.GetFileName(exe)} {string.Join(' ', args)} → {text}");
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException($"{Path.GetFileName(exe)} が起動しませんでした: {result.Combined}");
        }

        return text;
    }
}
