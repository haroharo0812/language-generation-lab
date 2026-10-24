using System.Text.Json;
using System.Text.RegularExpressions;
using LangGenLab.Core.Generation;

namespace LangGenLab.Core.Environments;

/// <summary>.NET SDK（C#・Visual Basic・F#）。公式の releases-index.json から最新の SDK を探し、SHA-512 で照合する。</summary>
public sealed class DotNetSdkRuntime : RuntimeDefinition
{
    public const string IndexUrl = "https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json";

    public override string Key => "dotnet";
    public override string Title => ".NET SDK";
    public override string[] Languages => ["csharp", "vb", "fsharp"];
    public override string Provider => "Microsoft（builds.dotnet.microsoft.com）";
    public override string HomeUrl => "https://dotnet.microsoft.com/download";
    public override string SizeNote => "ダウンロード 約 290 MB・展開後 約 850 MB";
    public override string SystemTool => "dotnet";
    public override bool SupportsPreview => true;

    public override async Task<RuntimeRelease> GetLatestAsync(Downloader downloader, bool preview, CancellationToken ct)
    {
        var index = await downloader.GetStringAsync(IndexUrl, ct).ConfigureAwait(false);
        var channelUrl = PickChannel(index, preview);
        var releases = await downloader.GetStringAsync(channelUrl, ct).ConfigureAwait(false);
        return ParseRelease(releases, channelUrl);
    }

    /// <summary>正式版なら support-phase が active の最新の系列、プレビューも含めるなら一番新しい系列（RC・preview）。</summary>
    public static string PickChannel(string indexJson, bool preview)
    {
        using var doc = JsonDocument.Parse(indexJson);
        foreach (var channel in doc.RootElement.GetProperty("releases-index").EnumerateArray())
        {
            var phase = channel.GetProperty("support-phase").GetString();
            if (preview || phase is "active" or "maintenance")
            {
                return channel.GetProperty("releases.json").GetString()!;
            }
        }

        throw new InvalidDataException("releases-index.json に使える系列がありません。");
    }

    public static RuntimeRelease ParseRelease(string releasesJson, string sourceUrl)
    {
        using var doc = JsonDocument.Parse(releasesJson);
        var release = doc.RootElement.GetProperty("releases")[0];
        var sdk = release.GetProperty("sdk");
        var version = sdk.GetProperty("version").GetString()!;
        var file = sdk.GetProperty("files").EnumerateArray().First(f => f.GetProperty("name").GetString() == "dotnet-sdk-win-x64.zip");
        return new RuntimeRelease
        {
            Version = version,
            DownloadUrl = file.GetProperty("url").GetString()!,
            HashAlgorithm = "SHA512",
            Hash = file.GetProperty("hash").GetString()!,
            IsPreview = version.Contains('-', StringComparison.Ordinal),
            SourceUrl = sourceUrl,
            Note = "SDK に入っている Roslyn・F# コンパイラーとランタイム " + release.GetProperty("release-version").GetString(),
        };
    }

    protected override async Task AfterInstallAsync(InstallContext ctx, RuntimeManifest manifest) =>
        await CheckRunsAsync(ctx, Path.Combine(manifest.Root, "dotnet.exe"), "--version").ConfigureAwait(false);
}

/// <summary>JDK（Java）。Oracle が運営する jdk.java.net の OpenJDK（GPL）を使い、公開の .sha256 で照合する。</summary>
public sealed partial class JdkRuntime : RuntimeDefinition
{
    public const string HomePage = "https://jdk.java.net/";

    public override string Key => "java";
    public override string Title => "JDK（OpenJDK）";
    public override string[] Languages => ["java"];
    public override string Provider => "Oracle（jdk.java.net の OpenJDK ビルド）";
    public override string HomeUrl => HomePage;
    public override string SizeNote => "ダウンロード 約 200 MB・展開後 約 330 MB";
    public override string SystemTool => "javac";
    public override bool SupportsPreview => true;

    public override async Task<RuntimeRelease> GetLatestAsync(Downloader downloader, bool preview, CancellationToken ct)
    {
        var home = await downloader.GetStringAsync(HomePage, ct).ConfigureAwait(false);
        var feature = FeatureVersion(home, preview);
        var page = $"{HomePage}{feature}/";
        var html = await downloader.GetStringAsync(page, ct).ConfigureAwait(false);
        var url = ZipRegex().Match(html);
        if (!url.Success)
        {
            throw new InvalidDataException($"{page} に Windows x64 の zip が見つかりません。");
        }

        var sha = (await downloader.GetStringAsync(url.Value + ".sha256", ct).ConfigureAwait(false)).Trim().Split(' ', '\t', '\n')[0];
        return new RuntimeRelease
        {
            Version = VersionOf(url.Value),
            DownloadUrl = url.Value,
            HashAlgorithm = "SHA256",
            Hash = sha,
            IsPreview = preview,
            SourceUrl = page,
            Note = preview ? "早期アクセス版（Early Access）" : "正式版（GA）",
        };
    }

    /// <summary>トップページの「Ready for use: JDK 27」（正式版）または「Early access: JDK 28」から機能リリースの番号を取る。</summary>
    public static int FeatureVersion(string homeHtml, bool preview)
    {
        var m = (preview ? EarlyAccessRegex() : ReadyRegex()).Match(homeHtml);
        if (!m.Success)
        {
            throw new InvalidDataException("jdk.java.net のトップページから JDK の版を読めません。");
        }

        return int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>openjdk-27.0.1.0.2_windows-x64_bin.zip → 27.0.1.0.2、openjdk-28-ea+20_windows… → 28-ea+20。</summary>
    public static string VersionOf(string url) => FileVersionRegex().Match(url) is { Success: true } m ? m.Groups[1].Value : "?";

    protected override string Normalize(string version) => version.Replace("-ea+", ".0.0.", StringComparison.Ordinal);

    protected override async Task AfterInstallAsync(InstallContext ctx, RuntimeManifest manifest) =>
        await CheckRunsAsync(ctx, Path.Combine(manifest.Root, "bin", "javac.exe"), "-version").ConfigureAwait(false);

    [GeneratedRegex(@"Ready for use:\s*<a href=""/(\d+)/"">")]
    private static partial Regex ReadyRegex();

    [GeneratedRegex(@"Early access:\s*<a href=""/(\d+)/"">")]
    private static partial Regex EarlyAccessRegex();

    [GeneratedRegex(@"https://download\.java\.net/java/[^""]+_windows-x64_bin\.zip")]
    private static partial Regex ZipRegex();

    [GeneratedRegex(@"openjdk-([0-9][^_]*)_windows")]
    private static partial Regex FileVersionRegex();
}

/// <summary>Python（CPython）。python.org の API で最新版を探し、Windows embeddable package を SHA-256 で照合する。</summary>
public sealed partial class PythonRuntime : RuntimeDefinition
{
    public const string ReleasesApi = "https://www.python.org/api/v2/downloads/release/?is_published=true";

    public override string Key => "python";
    public override string Title => "Python（CPython）";
    public override string[] Languages => ["python"];
    public override string Provider => "Python Software Foundation（python.org）";
    public override string HomeUrl => "https://www.python.org/downloads/windows/";
    public override string SizeNote => "ダウンロード 約 12 MB・展開後 約 30 MB（embeddable 版）";
    public override string SystemTool => "python";
    public override bool SupportsPreview => true;

    public override async Task<RuntimeRelease> GetLatestAsync(Downloader downloader, bool preview, CancellationToken ct)
    {
        var releases = await downloader.GetStringAsync(ReleasesApi, ct).ConfigureAwait(false);

        // 出たばかりの版（特にプレビュー）は、Windows の embeddable package がまだ無いことがある。そのときは 1 つ前の版を見る
        foreach (var (version, id) in PickReleases(releases, preview).Take(5))
        {
            var files = await downloader.GetStringAsync($"https://www.python.org/api/v2/downloads/release_file/?release={id}", ct).ConfigureAwait(false);
            using var doc = JsonDocument.Parse(files);
            var embed = doc.RootElement.EnumerateArray().FirstOrDefault(f => (f.GetProperty("url").GetString() ?? "").EndsWith("-embed-amd64.zip", StringComparison.Ordinal));
            if (embed.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            return new RuntimeRelease
            {
                Version = version,
                DownloadUrl = embed.GetProperty("url").GetString()!,
                HashAlgorithm = "SHA256",
                Hash = embed.GetProperty("sha256_sum").GetString() ?? "",
                Size = embed.TryGetProperty("filesize", out var size) && size.ValueKind == JsonValueKind.Number ? size.GetInt64() : 0,
                IsPreview = !StableRegex().IsMatch(version),
                SourceUrl = ReleasesApi,
                Note = "Windows embeddable package（64 ビット）",
            };
        }

        throw new InvalidDataException("python.org の新しい版に、Windows の embeddable package（64 ビット）がありません。");
    }

    /// <summary>「Python 3.15.1」のような公開済みの版のうち、いちばん新しいもの（プレビューを含めないなら a・b・rc を除く）。</summary>
    public static (string Version, string Id) PickRelease(string json, bool preview) => PickReleases(json, preview).First();

    /// <summary>公開済みの版を、新しい順に並べる。</summary>
    public static IEnumerable<(string Version, string Id)> PickReleases(string json, bool preview)
    {
        using var doc = JsonDocument.Parse(json);
        var candidates = new List<(string Version, string Id)>();
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            var m = NameRegex().Match(r.GetProperty("name").GetString() ?? "");
            if (!m.Success)
            {
                continue;
            }

            var version = m.Groups[1].Value;
            if (!preview && !StableRegex().IsMatch(version))
            {
                continue;
            }

            var uri = r.GetProperty("resource_uri").GetString() ?? "";
            candidates.Add((version, IdRegex().Match(uri).Groups[1].Value));
        }

        return candidates.OrderByDescending(c => c.Version, Comparer<string>.Create(ComparePython)).ToList();
    }

    /// <summary>3.15.0a1 &lt; 3.15.0b1 &lt; 3.15.0rc1 &lt; 3.15.0 &lt; 3.15.1。</summary>
    public static int ComparePython(string a, string b)
    {
        static (int, int, int, int, int) Key(string v)
        {
            var m = PartsRegex().Match(v);
            var stage = m.Groups[4].Value switch { "a" => 0, "b" => 1, "rc" => 2, _ => 3 };
            int N(Group g) => g.Success && g.Value.Length > 0 ? int.Parse(g.Value, System.Globalization.CultureInfo.InvariantCulture) : 0;
            return (N(m.Groups[1]), N(m.Groups[2]), N(m.Groups[3]), stage, N(m.Groups[5]));
        }

        return Key(a).CompareTo(Key(b));
    }

    public override bool IsNewer(string candidate, string current) => ComparePython(candidate, current) > 0;

    protected override async Task AfterInstallAsync(InstallContext ctx, RuntimeManifest manifest) =>
        await CheckRunsAsync(ctx, Path.Combine(manifest.Root, "python.exe"), "--version").ConfigureAwait(false);

    [GeneratedRegex(@"^Python (\d+\.\d+\.\d+(?:(?:a|b|rc)\d+)?)$")]
    private static partial Regex NameRegex();

    [GeneratedRegex(@"^\d+\.\d+\.\d+$")]
    private static partial Regex StableRegex();

    [GeneratedRegex(@"/(\d+)/?$")]
    private static partial Regex IdRegex();

    [GeneratedRegex(@"^(\d+)\.(\d+)\.(\d+)(a|b|rc)?(\d+)?")]
    private static partial Regex PartsRegex();
}

/// <summary>GitHub Releases で配る実行環境の共通部分（アセットの SHA-256 は GitHub が公開する digest で照合する）。</summary>
public abstract class GitHubReleaseRuntime : RuntimeDefinition
{
    protected abstract string Repository { get; }

    /// <summary>リリースのタグから版を取り出す。版でないタグなら null。</summary>
    protected abstract string? VersionFromTag(string tag);

    protected abstract bool IsAsset(string name);

    public override async Task<RuntimeRelease> GetLatestAsync(Downloader downloader, bool preview, CancellationToken ct)
    {
        var url = $"https://api.github.com/repos/{Repository}/releases?per_page=30";
        var json = await downloader.GetStringAsync(url, ct).ConfigureAwait(false);
        return Pick(json, preview) ?? throw new InvalidDataException($"{Repository} のリリースに Windows 用の配布物が見つかりません。");
    }

    public RuntimeRelease? Pick(string json, bool preview)
    {
        using var doc = JsonDocument.Parse(json);
        var candidates = new List<RuntimeRelease>();
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            if (release.TryGetProperty("draft", out var draft) && draft.GetBoolean())
            {
                continue;
            }

            var isPre = release.GetProperty("prerelease").GetBoolean();
            var version = VersionFromTag(release.GetProperty("tag_name").GetString() ?? "");
            if (version is null || (isPre && !preview))
            {
                continue;
            }

            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString() ?? "";
                if (!IsAsset(name))
                {
                    continue;
                }

                var digest = asset.TryGetProperty("digest", out var d) ? d.GetString() ?? "" : "";
                candidates.Add(new RuntimeRelease
                {
                    Version = version,
                    DownloadUrl = asset.GetProperty("browser_download_url").GetString()!,
                    FileName = name,
                    HashAlgorithm = digest.StartsWith("sha256:", StringComparison.Ordinal) ? "SHA256" : "",
                    Hash = digest.StartsWith("sha256:", StringComparison.Ordinal) ? digest["sha256:".Length..] : "",
                    Size = asset.GetProperty("size").GetInt64(),
                    IsPreview = isPre,
                    SourceUrl = release.GetProperty("html_url").GetString() ?? "",
                });
            }
        }

        return candidates.OrderByDescending(c => c.Version, Comparer<string>.Create((a, b) => IsNewer(a, b) ? 1 : IsNewer(b, a) ? -1 : 0)).FirstOrDefault();
    }
}

/// <summary>PowerShell 7（GitHub Releases の win-x64.zip）。</summary>
public sealed partial class PowerShellRuntime : GitHubReleaseRuntime
{
    public override string Key => "pwsh";
    public override string Title => "PowerShell 7";
    public override string[] Languages => ["powershell"];
    public override string Provider => "Microsoft（GitHub の PowerShell/PowerShell）";
    public override string HomeUrl => "https://github.com/PowerShell/PowerShell/releases";
    public override string SizeNote => "ダウンロード 約 105 MB・展開後 約 260 MB";
    public override string SystemTool => "pwsh";
    public override bool SupportsPreview => true;
    protected override string Repository => "PowerShell/PowerShell";

    protected override string? VersionFromTag(string tag) => TagRegex().Match(tag) is { Success: true } m ? m.Groups[1].Value : null;

    protected override bool IsAsset(string name) => name.StartsWith("PowerShell-", StringComparison.Ordinal) && name.EndsWith("-win-x64.zip", StringComparison.Ordinal);

    protected override async Task AfterInstallAsync(InstallContext ctx, RuntimeManifest manifest) =>
        await CheckRunsAsync(ctx, Path.Combine(manifest.Root, "pwsh.exe"), "-NoLogo", "-NoProfile", "-Command", "$PSVersionTable.PSVersion.ToString()").ConfigureAwait(false);

    [GeneratedRegex(@"^v(\d+\.\d+\.\d+(?:-[0-9A-Za-z.]+)?)$")]
    private static partial Regex TagRegex();
}

/// <summary>Ruby（ruby-lang.org が Windows 用に案内している RubyInstaller。7z を Windows の tar.exe で展開する）。</summary>
public sealed partial class RubyRuntime : GitHubReleaseRuntime
{
    public override string Key => "ruby";
    public override string Title => "Ruby（RubyInstaller）";
    public override string[] Languages => ["ruby"];
    public override string Provider => "RubyInstaller（ruby-lang.org のダウンロードページが案内する Windows 版）";
    public override string HomeUrl => "https://www.ruby-lang.org/ja/downloads/";
    public override string SizeNote => "ダウンロード 約 18 MB・展開後 約 120 MB";
    public override string SystemTool => "ruby";
    public override bool SupportsPreview => true;

    /// <summary>
    /// RubyInstaller の x64-ucrt-ruby400.dll は、同梱の DLL を「専用アセンブリ」（bin\ruby_builtin_dlls の manifest）で読み込む。
    /// Windows は、AppContainer（サンドボックス）に書き込みを許したフォルダー（%LOCALAPPDATA% の多くがそう）では
    /// この専用アセンブリを使わず、ruby.exe が 0xC0150002（アクティブ化コンテキストの生成に失敗）で止まる。
    /// そこで Ruby だけは、そうした許可を受け継がない %LOCALAPPDATA%\Programs（ユーザーごとのプログラムの標準の場所）に入れる。
    /// </summary>
    public override string InstallBase(string toolsRoot) =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "LangGenLab-runtimes", Key);
    protected override string Repository => "oneclick/rubyinstaller2";

    protected override string? VersionFromTag(string tag) => TagRegex().Match(tag) is { Success: true } m ? m.Groups[1].Value : null;

    protected override bool IsAsset(string name) => AssetRegex().IsMatch(name);

    /// <summary>RubyInstaller の版 4.0.9-1 の「-1」はパッケージの番号なので、Ruby の版の比較では外す。</summary>
    protected override string Normalize(string version) => PackageSuffixRegex().Replace(version, "");

    protected override async Task AfterInstallAsync(InstallContext ctx, RuntimeManifest manifest) =>
        await CheckRunsAsync(ctx, Path.Combine(manifest.Root, "bin", "ruby.exe"), "--version").ConfigureAwait(false);

    [GeneratedRegex(@"^RubyInstaller-(\d+\.\d+\.\d+(?:\.\w+)?-\d+)$")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"^rubyinstaller-\d[^/]*-x64\.7z$")]
    private static partial Regex AssetRegex();

    [GeneratedRegex(@"-\d+$")]
    private static partial Regex PackageSuffixRegex();
}

/// <summary>Node.js（TypeScript の出力を実行する。npm も入る）。nodejs.org の index.json と SHASUMS256.txt を使う。</summary>
public sealed class NodeRuntime : RuntimeDefinition
{
    public const string IndexUrl = "https://nodejs.org/dist/index.json";

    public override string Key => "node";
    public override string Title => "Node.js（TypeScript の実行と npm）";
    public override string[] Languages => ["typescript"];
    public override string Provider => "OpenJS Foundation（nodejs.org）";
    public override string HomeUrl => "https://nodejs.org/";
    public override string SizeNote => "ダウンロード 約 33 MB・展開後 約 100 MB";
    public override string SystemTool => "node";
    public override bool SupportsPreview => true;

    public override async Task<RuntimeRelease> GetLatestAsync(Downloader downloader, bool preview, CancellationToken ct)
    {
        var (version, _) = Pick(await downloader.GetStringAsync(IndexUrl, ct).ConfigureAwait(false), preview);
        var file = $"node-{version}-win-x64.zip";
        var sums = await downloader.GetStringAsync($"https://nodejs.org/dist/{version}/SHASUMS256.txt", ct).ConfigureAwait(false);
        var hash = sums.Split('\n').Select(l => l.Trim().Split("  ")).First(p => p.Length == 2 && p[1] == file)[0];
        return new RuntimeRelease
        {
            Version = version.TrimStart('v'),
            DownloadUrl = $"https://nodejs.org/dist/{version}/{file}",
            FileName = file,
            HashAlgorithm = "SHA256",
            Hash = hash,
            IsPreview = preview,
            SourceUrl = IndexUrl,
            Note = preview ? "Current（最新機能の系列）" : "LTS（長期サポート）",
        };
    }

    /// <summary>LTS の最新（プレビューを含めるなら、LTS かどうかによらず最新）。</summary>
    public static (string Version, bool Lts) Pick(string json, bool preview)
    {
        using var doc = JsonDocument.Parse(json);
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            var lts = r.GetProperty("lts").ValueKind == JsonValueKind.String;
            var hasZip = r.GetProperty("files").EnumerateArray().Any(f => f.GetString() == "win-x64-zip");
            if (hasZip && (preview || lts))
            {
                return (r.GetProperty("version").GetString()!, lts);
            }
        }

        throw new InvalidDataException("nodejs.org の index.json に Windows 用の版がありません。");
    }

    protected override async Task AfterInstallAsync(InstallContext ctx, RuntimeManifest manifest) =>
        await CheckRunsAsync(ctx, Path.Combine(manifest.Root, "node.exe"), "--version").ConfigureAwait(false);
}

/// <summary>TypeScript コンパイラー（npm の公式パッケージ typescript）。Node.js の npm で、このアプリ専用のフォルダーに入れる。</summary>
public sealed class TypeScriptRuntime : RuntimeDefinition
{
    public const string RegistryUrl = "https://registry.npmjs.org/typescript";

    public override string Key => "typescript";
    public override string Title => "TypeScript コンパイラー（tsc）";
    public override string[] Languages => ["typescript"];
    public override string Provider => "Microsoft（npm の typescript パッケージ）";
    public override string HomeUrl => "https://www.typescriptlang.org/download/";
    public override string SizeNote => "ダウンロード 約 10 MB・展開後 約 30 MB（Node.js が必要）";
    public override string SystemTool => "tsc";
    public override bool SupportsPreview => true;
    public override string? Requires => "node";

    /// <summary>以前の版のアプリが記録なしで入れた tsc も、アプリ専用として扱う（package.json から版を読む）。</summary>
    public override RuntimeManifest? LoadManaged(string toolsRoot)
    {
        var manifest = RuntimeManifest.Load(toolsRoot, Key);
        var package = Path.Combine(toolsRoot, Key, "node_modules", "typescript", "package.json");
        if (manifest is not null || !File.Exists(package))
        {
            return manifest;
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(package));
        return new RuntimeManifest
        {
            Key = Key,
            Version = doc.RootElement.GetProperty("version").GetString() ?? "?",
            Root = Path.Combine(toolsRoot, Key),
            InstalledAt = File.GetLastWriteTime(package),
            DownloadUrl = "typescript",
        };
    }

    public override async Task<RuntimeRelease> GetLatestAsync(Downloader downloader, bool preview, CancellationToken ct)
    {
        using var doc = JsonDocument.Parse(await downloader.GetStringAsync(RegistryUrl, ct).ConfigureAwait(false));
        var tags = doc.RootElement.GetProperty("dist-tags");
        var version = preview && tags.TryGetProperty("beta", out var beta) && IsNewer(beta.GetString()!, tags.GetProperty("latest").GetString()!)
            ? beta.GetString()!
            : tags.GetProperty("latest").GetString()!;
        return new RuntimeRelease
        {
            Version = version,
            DownloadUrl = "typescript@" + version,
            IsPreview = version.Contains('-', StringComparison.Ordinal),
            SourceUrl = RegistryUrl,
            Note = "npm が公開の integrity（SHA-512）で検証して入れる",
        };
    }

    public override async Task<RuntimeManifest> InstallAsync(InstallContext ctx, RuntimeRelease release)
    {
        var npm = await ctx.Tools.GetAsync("npm", ctx.Cancellation).ConfigureAwait(false);
        if (!npm.Found)
        {
            throw new InvalidOperationException("npm が見つかりません。先に「Node.js」を作成してください。");
        }

        var dir = ctx.Tools.TypeScriptToolDirectory;
        Directory.CreateDirectory(dir);
        ctx.Report($"npm install {release.DownloadUrl}（{dir}）…");
        var result = await ProcessRunner.RunAsync(npm.Path!, ["install", "--prefix", dir, release.DownloadUrl, "--no-audit", "--no-fund"], dir, TimeSpan.FromMinutes(10), ctx.Cancellation,
            npm.Path!.StartsWith(ctx.ToolsRoot, StringComparison.OrdinalIgnoreCase) ? new Dictionary<string, string> { ["PATH"] = Path.GetDirectoryName(npm.Path)! + ";" + Environment.GetEnvironmentVariable("PATH") } : null).ConfigureAwait(false);
        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException("npm install に失敗しました: " + result.Combined);
        }

        var manifest = new RuntimeManifest { Key = Key, Version = release.Version, Root = dir, InstalledAt = DateTime.Now, DownloadUrl = release.DownloadUrl, IsPreview = release.IsPreview };
        manifest.Save(ctx.ToolsRoot);
        return manifest;
    }
}

/// <summary>Go。go.dev/dl の JSON（SHA-256 つき）から最新版の zip を入れる。</summary>
public sealed class GoRuntime : RuntimeDefinition
{
    public const string DownloadsJson = "https://go.dev/dl/?mode=json";

    public override string Key => "go";
    public override string Title => "Go";
    public override string[] Languages => ["go"];
    public override string Provider => "Go プロジェクト（go.dev）";
    public override string HomeUrl => "https://go.dev/dl/";
    public override string SizeNote => "ダウンロード 約 80 MB・展開後 約 250 MB";
    public override string SystemTool => "go";
    public override bool SupportsPreview => true;

    public override async Task<RuntimeRelease> GetLatestAsync(Downloader downloader, bool preview, CancellationToken ct) =>
        Pick(await downloader.GetStringAsync(preview ? DownloadsJson + "&include=all" : DownloadsJson, ct).ConfigureAwait(false), preview);

    public static RuntimeRelease Pick(string json, bool preview)
    {
        using var doc = JsonDocument.Parse(json);
        foreach (var r in doc.RootElement.EnumerateArray())
        {
            var stable = r.GetProperty("stable").GetBoolean();
            if (!stable && !preview)
            {
                continue;
            }

            var file = r.GetProperty("files").EnumerateArray().FirstOrDefault(f =>
                f.GetProperty("os").GetString() == "windows" && f.GetProperty("arch").GetString() == "amd64" && f.GetProperty("kind").GetString() == "archive");
            if (file.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var name = file.GetProperty("filename").GetString()!;
            return new RuntimeRelease
            {
                Version = r.GetProperty("version").GetString()!["go".Length..],
                DownloadUrl = "https://go.dev/dl/" + name,
                FileName = name,
                HashAlgorithm = "SHA256",
                Hash = file.GetProperty("sha256").GetString()!,
                Size = file.GetProperty("size").GetInt64(),
                IsPreview = !stable,
                SourceUrl = DownloadsJson,
            };
        }

        throw new InvalidDataException("go.dev/dl に Windows amd64 の zip がありません。");
    }

    protected override async Task AfterInstallAsync(InstallContext ctx, RuntimeManifest manifest) =>
        await CheckRunsAsync(ctx, Path.Combine(manifest.Root, "bin", "go.exe"), "version").ConfigureAwait(false);
}

/// <summary>
/// Rust。公式の rustup-init.exe（SHA-256 で照合）で、このアプリ専用の RUSTUP_HOME・CARGO_HOME に stable を入れる。
/// 最新化は rustup update。リンクには Visual Studio の C++ ビルドツール（MSVC）を使う。
/// </summary>
public sealed partial class RustRuntime : RuntimeDefinition
{
    public const string InitUrl = "https://static.rust-lang.org/rustup/dist/x86_64-pc-windows-msvc/rustup-init.exe";

    public override string Key => "rust";
    public override string Title => "Rust（rustup・stable）";
    public override string[] Languages => ["rust"];
    public override string Provider => "Rust プロジェクト（static.rust-lang.org の rustup）";
    public override string HomeUrl => "https://www.rust-lang.org/tools/install";
    public override string SizeNote => "ダウンロード 約 90 MB・展開後 約 600 MB（minimal プロファイル。リンクに MSVC が必要）";
    public override string SystemTool => "rustc";
    public override bool SupportsPreview => true;

    public override async Task<RuntimeRelease> GetLatestAsync(Downloader downloader, bool preview, CancellationToken ct)
    {
        var channel = preview ? "beta" : "stable";
        var toml = await downloader.GetStringAsync($"https://static.rust-lang.org/dist/channel-rust-{channel}.toml", ct).ConfigureAwait(false);
        var sha = (await downloader.GetStringAsync(InitUrl + ".sha256", ct).ConfigureAwait(false)).Trim().Split(' ')[0];
        return new RuntimeRelease
        {
            Version = VersionFromToml(toml),
            DownloadUrl = InitUrl,
            FileName = "rustup-init.exe",
            HashAlgorithm = "SHA256",
            Hash = sha,
            IsPreview = preview,
            SourceUrl = $"https://static.rust-lang.org/dist/channel-rust-{channel}.toml",
            Note = channel + " チャネル（rustup-init.exe は SHA-256 で照合し、各部品は rustup が公式の値で検証する）",
        };
    }

    /// <summary>channel-rust-stable.toml の [pkg.rust] の version = "1.99.1 (58cf8f9c3 2026-10-13)" から 1.99.1 を取る。</summary>
    public static string VersionFromToml(string toml)
    {
        var at = toml.IndexOf("[pkg.rust]", StringComparison.Ordinal);
        var m = TomlVersionRegex().Match(toml, Math.Max(0, at));
        return m.Success ? m.Groups[1].Value : throw new InvalidDataException("channel-rust の toml から版を読めません。");
    }

    public override async Task<RuntimeManifest> InstallAsync(InstallContext ctx, RuntimeRelease release)
    {
        var home = Path.Combine(ctx.ToolsRoot, Key);
        var env = RustEnvironment(home);
        var channel = release.IsPreview ? "beta" : "stable";
        var rustup = Path.Combine(home, "cargo", "bin", "rustup.exe");
        ProcessResult result;
        if (File.Exists(rustup))
        {
            ctx.Report($"rustup update {channel}（すでに入っている Rust を最新化します）…");
            result = await ProcessRunner.RunAsync(rustup, ["toolchain", "install", channel, "--profile", "minimal"], home, TimeSpan.FromMinutes(30), ctx.Cancellation, env).ConfigureAwait(false);
            if (result.ExitCode == 0)
            {
                result = await ProcessRunner.RunAsync(rustup, ["default", channel], home, TimeSpan.FromMinutes(5), ctx.Cancellation, env).ConfigureAwait(false);
            }
        }
        else
        {
            var init = Path.Combine(home, "_download", "rustup-init.exe");
            await ctx.Downloader.DownloadAsync(release.DownloadUrl, init, ctx.Progress, ctx.Cancellation).ConfigureAwait(false);
            await Downloader.VerifyAsync(init, "SHA256", release.Hash, ctx.Cancellation).ConfigureAwait(false);
            ctx.Report("rustup-init.exe の SHA-256 が公式の値と一致しました。Rust を入れています（数分かかります）…");
            result = await ProcessRunner.RunAsync(init, ["-y", "--no-modify-path", "--profile", "minimal", "--default-toolchain", channel], home, TimeSpan.FromMinutes(30), ctx.Cancellation, env).ConfigureAwait(false);
            TryDelete(init);
        }

        if (result.ExitCode != 0)
        {
            throw new InvalidOperationException("Rust を入れられませんでした: " + result.Combined);
        }

        var rustc = FindRustc(home, channel) ?? throw new InvalidOperationException("rustc.exe が見つかりません。");
        var version = await CheckRunsAsync(ctx, rustc, "--version").ConfigureAwait(false);
        var manifest = new RuntimeManifest
        {
            Key = Key,
            Version = RustcVersionRegex().Match(version) is { Success: true } m ? m.Groups[1].Value : release.Version,
            Root = home,
            InstalledAt = DateTime.Now,
            DownloadUrl = release.DownloadUrl,
            Hash = release.Hash,
            IsPreview = release.IsPreview,
        };
        manifest.Save(ctx.ToolsRoot);
        return manifest;
    }

    public static Dictionary<string, string> RustEnvironment(string home) => new()
    {
        ["RUSTUP_HOME"] = Path.Combine(home, "rustup"),
        ["CARGO_HOME"] = Path.Combine(home, "cargo"),
    };

    /// <summary>rustup の代理（cargo\bin\rustc.exe）は RUSTUP_HOME が要るので、ツールチェーンの本物の rustc.exe を直接使う。</summary>
    public static string? FindRustc(string home, string channel = "stable")
    {
        var toolchains = Path.Combine(home, "rustup", "toolchains");
        if (!Directory.Exists(toolchains))
        {
            return null;
        }

        return Directory.GetDirectories(toolchains)
            .OrderBy(d => Path.GetFileName(d).StartsWith(channel, StringComparison.Ordinal) ? 0 : 1)
            .Select(d => Path.Combine(d, "bin", "rustc.exe"))
            .FirstOrDefault(File.Exists);
    }

    [GeneratedRegex(@"version = ""(\d+\.\d+\.\d+(?:-beta(?:\.\d+)?)?)")]
    private static partial Regex TomlVersionRegex();

    [GeneratedRegex(@"rustc (\d+\.\d+\.\d+(?:-beta(?:\.\d+)?)?)")]
    private static partial Regex RustcVersionRegex();
}

/// <summary>PHP（windows.php.net の公式ビルド。releases.json の SHA-256 で照合する。NTS の x64 版）。</summary>
public sealed class PhpRuntime : RuntimeDefinition
{
    public const string ReleasesJson = "https://windows.php.net/downloads/releases/releases.json";

    public override string Key => "php";
    public override string Title => "PHP（Windows 版）";
    public override string[] Languages => ["php"];
    public override string Provider => "The PHP Group（windows.php.net）";
    public override string HomeUrl => "https://windows.php.net/download/";
    public override string SizeNote => "ダウンロード 約 35 MB・展開後 約 110 MB（Visual C++ 再頒布可能パッケージが必要）";
    public override string SystemTool => "php";

    public override async Task<RuntimeRelease> GetLatestAsync(Downloader downloader, bool preview, CancellationToken ct) =>
        Pick(await downloader.GetStringAsync(ReleasesJson, ct).ConfigureAwait(false));

    public static RuntimeRelease Pick(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var series = doc.RootElement.EnumerateObject().OrderByDescending(p => p.Name, Comparer<string>.Create(Models.VersionOrder.CompareNumbers)).First();
        var build = series.Value.EnumerateObject().Where(p => p.Name.StartsWith("nts-", StringComparison.Ordinal) && p.Name.EndsWith("-x64", StringComparison.Ordinal))
            .OrderByDescending(p => p.Name, StringComparer.Ordinal).First();
        var zip = build.Value.GetProperty("zip");
        var path = zip.GetProperty("path").GetString()!;
        return new RuntimeRelease
        {
            Version = series.Value.GetProperty("version").GetString()!,
            DownloadUrl = "https://windows.php.net/downloads/releases/" + path,
            FileName = path,
            HashAlgorithm = "SHA256",
            Hash = zip.GetProperty("sha256").GetString()!,
            SourceUrl = ReleasesJson,
            Note = build.Name + "（スレッドセーフでない版。コマンドラインで使う）",
        };
    }

    protected override async Task AfterInstallAsync(InstallContext ctx, RuntimeManifest manifest) =>
        await CheckRunsAsync(ctx, Path.Combine(manifest.Root, "php.exe"), "--version").ConfigureAwait(false);
}
