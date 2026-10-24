using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using LangGenLab.Core.Data;
using LangGenLab.Core.Environments;
using LangGenLab.Core.Generation;

namespace LangGenLab.Tests;

/// <summary>
/// 実行環境の作成・最新化: 公式の配布元が返す形（JSON・HTML・toml）の読み方、ハッシュの照合、展開、版の比べ方。
/// 入力は、2026-10-24 に各配布元から取った実物を、必要な部分だけに縮めたもの。
/// </summary>
public class EnvironmentTests
{
    [Fact]
    public void DotNetPicksActiveChannelOrNewestPreview()
    {
        const string index = """
            {"releases-index":[
              {"channel-version":"11.0","support-phase":"go-live","releases.json":"https://builds.dotnet.microsoft.com/dotnet/release-metadata/11.0/releases.json"},
              {"channel-version":"10.0","support-phase":"active","releases.json":"https://builds.dotnet.microsoft.com/dotnet/release-metadata/10.0/releases.json"}]}
            """;
        Assert.EndsWith("/10.0/releases.json", DotNetSdkRuntime.PickChannel(index, preview: false), StringComparison.Ordinal);
        Assert.EndsWith("/11.0/releases.json", DotNetSdkRuntime.PickChannel(index, preview: true), StringComparison.Ordinal);

        const string releases = """
            {"releases":[{"release-version":"10.0.6","sdk":{"version":"10.0.402","files":[
              {"name":"dotnet-sdk-win-arm64.zip","url":"https://example/arm64.zip","hash":"aa"},
              {"name":"dotnet-sdk-win-x64.zip","url":"https://builds.dotnet.microsoft.com/dotnet/Sdk/10.0.402/dotnet-sdk-10.0.402-win-x64.zip","hash":"0123abcd"}]}}]}
            """;
        var release = DotNetSdkRuntime.ParseRelease(releases, "src");
        Assert.Equal("10.0.402", release.Version);
        Assert.Equal("SHA512", release.HashAlgorithm);
        Assert.Equal("0123abcd", release.Hash);
        Assert.EndsWith("win-x64.zip", release.DownloadUrl, StringComparison.Ordinal);
        Assert.False(release.IsPreview);
    }

    [Fact]
    public void JdkReadsReadyForUseAndFileVersion()
    {
        const string home = """<p>Ready for use: <a href="/27/">JDK 27</a></p><p>Early access: <a href="/28/">JDK 28</a></p>""";
        Assert.Equal(27, JdkRuntime.FeatureVersion(home, preview: false));
        Assert.Equal(28, JdkRuntime.FeatureVersion(home, preview: true));
        Assert.Equal("27.0.1.0.2", JdkRuntime.VersionOf("https://download.java.net/java/GA/jdk27.0.1/x/openjdk-27.0.1.0.2_windows-x64_bin.zip"));
        Assert.Equal("28-ea+20", JdkRuntime.VersionOf("https://download.java.net/java/early_access/jdk28/20/GPL/openjdk-28-ea+20_windows-x64_bin.zip"));

        var jdk = new JdkRuntime();
        Assert.True(jdk.IsNewer("27.0.1.0.2", "25.0.4.1"));
        Assert.True(jdk.IsNewer("28-ea+20", "27.0.1.0.2"));
        Assert.False(jdk.IsNewer("27.0.1.0.2", "27.0.1.0.2"));
    }

    [Fact]
    public void PythonOrdersPreReleasesBeforeFinal()
    {
        Assert.True(PythonRuntime.ComparePython("3.15.0a1", "3.15.0b1") < 0);
        Assert.True(PythonRuntime.ComparePython("3.15.0rc2", "3.15.0") < 0);
        Assert.True(PythonRuntime.ComparePython("3.15.1", "3.15.0") > 0);
        Assert.True(PythonRuntime.ComparePython("3.14.9", "3.15.0a1") < 0);

        const string json = """
            [{"name":"Python 3.14.9","resource_uri":"https://www.python.org/api/v2/downloads/release/1101/"},
             {"name":"Python 3.15.1","resource_uri":"https://www.python.org/api/v2/downloads/release/1102/"},
             {"name":"Python 3.16.0a1","resource_uri":"https://www.python.org/api/v2/downloads/release/1103/"},
             {"name":"Python install manager 26.1","resource_uri":"https://www.python.org/api/v2/downloads/release/1104/"}]
            """;
        Assert.Equal(("3.15.1", "1102"), PythonRuntime.PickRelease(json, preview: false));
        Assert.Equal(("3.16.0a1", "1103"), PythonRuntime.PickRelease(json, preview: true));
    }

    [Fact]
    public void GitHubReleasesUseAssetDigestAndSkipPreReleases()
    {
        const string json = """
            [{"tag_name":"v7.7.0-preview.3","prerelease":true,"draft":false,"html_url":"https://github.com/PowerShell/PowerShell/releases/tag/v7.7.0-preview.3",
              "assets":[{"name":"PowerShell-7.7.0-preview.3-win-x64.zip","browser_download_url":"https://example/pre.zip","size":1,"digest":"sha256:bb"}]},
             {"tag_name":"v7.6.8","prerelease":false,"draft":false,"html_url":"https://github.com/PowerShell/PowerShell/releases/tag/v7.6.8",
              "assets":[{"name":"PowerShell-7.6.8-win-x64.msi","browser_download_url":"https://example/a.msi","size":1,"digest":"sha256:cc"},
                        {"name":"PowerShell-7.6.8-win-x64.zip","browser_download_url":"https://example/ps.zip","size":106000000,"digest":"sha256:aa"}]}]
            """;
        var pwsh = new PowerShellRuntime();
        var stable = pwsh.Pick(json, preview: false)!;
        Assert.Equal("7.6.8", stable.Version);
        Assert.Equal("aa", stable.Hash);
        Assert.Equal("SHA256", stable.HashAlgorithm);
        Assert.Equal("7.7.0-preview.3", pwsh.Pick(json, preview: true)!.Version);

        const string ruby = """
            [{"tag_name":"RubyInstaller-4.0.9-1","prerelease":false,"html_url":"h",
              "assets":[{"name":"rubyinstaller-devkit-4.0.9-1-x64.exe","browser_download_url":"https://example/dk.exe","size":1,"digest":"sha256:01"},
                        {"name":"rubyinstaller-4.0.9-1-x64.7z","browser_download_url":"https://example/r.7z","size":17746244,"digest":"sha256:02"}]}]
            """;
        var rb = new RubyRuntime().Pick(ruby, preview: false)!;
        Assert.Equal("4.0.9-1", rb.Version);
        Assert.EndsWith(".7z", rb.FileName, StringComparison.Ordinal);
        Assert.True(new RubyRuntime().IsNewer("4.0.10-1", "4.0.9-1"));
    }

    [Fact]
    public void NodeGoPhpRustOracleParsersReadOfficialFormats()
    {
        const string node = """
            [{"version":"v26.12.1","lts":false,"files":["linux-x64","win-x64-zip"]},
             {"version":"v24.22.1","lts":"Krypton","files":["linux-x64","win-x64-msi","win-x64-zip"]},
             {"version":"v24.22.0","lts":"Krypton","files":["win-x64-zip"]}]
            """;
        Assert.Equal(("v24.22.1", true), NodeRuntime.Pick(node, preview: false));
        Assert.Equal(("v26.12.1", false), NodeRuntime.Pick(node, preview: true));

        const string go = """
            [{"version":"go1.28rc1","stable":false,"files":[{"filename":"go1.28rc1.windows-amd64.zip","os":"windows","arch":"amd64","kind":"archive","sha256":"11","size":1}]},
             {"version":"go1.27.3","stable":true,"files":[
               {"filename":"go1.27.3.linux-amd64.tar.gz","os":"linux","arch":"amd64","kind":"archive","sha256":"22","size":1},
               {"filename":"go1.27.3.windows-amd64.msi","os":"windows","arch":"amd64","kind":"installer","sha256":"33","size":1},
               {"filename":"go1.27.3.windows-amd64.zip","os":"windows","arch":"amd64","kind":"archive","sha256":"44","size":79000000}]}]
            """;
        var goRelease = GoRuntime.Pick(go, preview: false);
        Assert.Equal("1.27.3", goRelease.Version);
        Assert.Equal("44", goRelease.Hash);
        Assert.Equal("https://go.dev/dl/go1.27.3.windows-amd64.zip", goRelease.DownloadUrl);
        Assert.Equal("1.28rc1", GoRuntime.Pick(go, preview: true).Version);

        const string php = """
            {"8.4":{"version":"8.4.15","nts-vs17-x64":{"zip":{"path":"php-8.4.15-nts-Win32-vs17-x64.zip","sha256":"84"}}},
             "8.5":{"version":"8.5.12","ts-vs17-x64":{"zip":{"path":"php-8.5.12-Win32-vs17-x64.zip","sha256":"t5"}},
                    "nts-vs17-x64":{"zip":{"path":"php-8.5.12-nts-Win32-vs17-x64.zip","sha256":"n5"}}}}
            """;
        var phpRelease = PhpRuntime.Pick(php);
        Assert.Equal("8.5.12", phpRelease.Version);
        Assert.Equal("n5", phpRelease.Hash);

        Assert.Equal("1.99.1", RustRuntime.VersionFromToml("manifest-version = \"2\"\n[pkg.cargo]\nversion = \"0.100.0 (x)\"\n[pkg.rust]\nversion = \"1.99.1 (58cf8f9c3 2026-10-13)\"\n"));

        const string tags = """{"name":"database/free","tags":["latest","latest-lite","23.26.2.0-lite","RDBMS_23.26.2.0.0DBRU_LINUX.X64_260401-lite","RDBMS_23.26.3.0.0DBRU_LINUX.X64_260704-lite","RDBMS_23.26.3.0.0DBRU_LINUX.X64_260704"]}""";
        Assert.Equal("23.26.3.0.0", OracleRuntime.VersionFromTags(tags));
    }

    [Fact]
    public async Task HashMismatchIsRejectedAndZipRootIsUnwrapped()
    {
        var dir = Path.Combine(Path.GetTempPath(), "lgl-env-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var zip = Path.Combine(dir, "tool.zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            {
                var entry = archive.CreateEntry("tool-1.0/bin/tool.txt");
                await using var stream = entry.Open();
                await stream.WriteAsync(Encoding.UTF8.GetBytes("hello"));
            }

            var sha256 = Convert.ToHexStringLower(SHA256.HashData(await File.ReadAllBytesAsync(zip)));
            await Downloader.VerifyAsync(zip, "SHA256", sha256.ToUpperInvariant(), CancellationToken.None);
            await Assert.ThrowsAsync<InvalidDataException>(() => Downloader.VerifyAsync(zip, "SHA256", new string('0', 64), CancellationToken.None));

            var root = await Downloader.ExtractAsync(zip, Path.Combine(dir, "out"), CancellationToken.None);
            Assert.Equal("tool-1.0", Path.GetFileName(root));
            Assert.True(File.Exists(Path.Combine(root, "bin", "tool.txt")));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void StatusTellsWhetherToCreateOrUpdate()
    {
        var go = new GoRuntime();
        var latest = new RuntimeRelease { Version = "1.27.3", DownloadUrl = "u" };
        Assert.Equal("未導入（作成できます）", new RuntimeStatus { Definition = go, Latest = latest }.StateText);

        var old = new RuntimeStatus { Definition = go, SystemVersion = "1.26.9", Latest = latest };
        Assert.True(old.CanUpdate);
        Assert.Equal("PC に導入済み", old.InUseOrigin);
        Assert.StartsWith("更新があります", old.StateText, StringComparison.Ordinal);

        var managed = new RuntimeStatus
        {
            Definition = go,
            SystemVersion = "1.26.9",
            Managed = new RuntimeManifest { Key = "go", Version = "1.27.3", Root = "r" },
            Latest = latest,
        };
        Assert.Equal("1.27.3", managed.InUseVersion);
        Assert.Equal("アプリ専用", managed.InUseOrigin);
        Assert.Equal("最新です", managed.StateText);
    }

    [Fact]
    public void ManagedToolIsPreferredOverPc()
    {
        var data = Path.Combine(Path.GetTempPath(), "lgl-tools-" + Guid.NewGuid().ToString("N"));
        try
        {
            var tools = new ToolLocator(data);
            var root = Path.Combine(tools.ToolsRoot, "php", "8.5.12");
            Directory.CreateDirectory(root);
            File.WriteAllText(Path.Combine(root, "php.exe"), "");
            Assert.Null(tools.ManagedPath("php"));

            new RuntimeManifest { Key = "php", Version = "8.5.12", Root = root }.Save(tools.ToolsRoot);
            Assert.Equal(Path.Combine(root, "php.exe"), tools.ManagedPath("php"));
            Assert.Null(tools.ManagedPath("go"));
        }
        finally
        {
            if (Directory.Exists(data))
            {
                Directory.Delete(data, recursive: true);
            }
        }
    }

    [Fact]
    public void EveryRuntimeHasOfficialSourceAndLanguages()
    {
        Assert.Equal(11, EnvironmentManager.All.Count);
        Assert.Equal(EnvironmentManager.All.Count, EnvironmentManager.All.Select(r => r.Key).Distinct().Count());
        foreach (var runtime in EnvironmentManager.All)
        {
            Assert.StartsWith("https://", runtime.HomeUrl, StringComparison.Ordinal);
            Assert.NotEmpty(runtime.Languages);
            Assert.All(runtime.Languages, code => Assert.NotNull(Core.Catalog.LanguageCatalog.Find(code)));
            Assert.False(string.IsNullOrWhiteSpace(runtime.SizeNote));
        }

        // 本物の生成に外部の実行環境が要る言語は、どれも［⑧ 実行環境］で作れる
        foreach (var lang in Core.Catalog.LanguageCatalog.All.Where(l => l.RealKind == Core.Models.RealGenerationKind.ExternalTool))
        {
            Assert.NotEmpty(EnvironmentManager.ForLanguage(lang.Code));
        }

        // TypeScript は Node.js が先に要る。並び順でも Node.js が先
        var all = EnvironmentManager.All.ToList();
        Assert.True(all.FindIndex(r => r.Key == "node") < all.FindIndex(r => r.Key == "typescript"));
    }
}

/// <summary>作成・最新化の記録（t_environment_history）を本物の DB で確かめる。</summary>
[Collection("db")]
public class EnvironmentHistoryTests
{
    private readonly DatabaseFixture _fixture;

    public EnvironmentHistoryTests(DatabaseFixture fixture)
    {
        _fixture = fixture;
    }

    [Fact]
    public void StartAndFinishAreRecorded()
    {
        var repo = new EnvironmentRepository(_fixture.Db);
        var id = repo.Start("go", "Go", "作成", "", "1.27.3", false, "https://go.dev/dl/go1.27.3.windows-amd64.zip", "44", "tester");
        Assert.Equal("実行中", repo.GetHistory().First(h => h.Id == id).Result);

        repo.Finish(id, "成功", "1.27.3", @"C:\tools\go\1.27.3\go", "ダウンロード完了\nSHA256 が一致");
        var entry = repo.GetHistory().First(h => h.Id == id);
        Assert.Equal("成功", entry.Result);
        Assert.NotNull(entry.FinishedAt);
        Assert.Equal(@"C:\tools\go\1.27.3\go", entry.InstallDir);
        Assert.Contains("SHA256", entry.Message, StringComparison.Ordinal);
    }
}
