using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using LangGenLab.Core.Generation;

namespace LangGenLab.Core.Environments;

/// <summary>
/// PL/SQL の実行環境: Oracle の公式コンテナーイメージ Oracle AI Database Free（lite 版）を Docker で動かす。
/// PL/SQL は Oracle Database の中で動く言語なので、データベースそのものが実行環境になる。
/// パスワードは使わず、コンテナーの中で OS 認証（sqlplus / as sysdba）して、学習用のスキーマ LGL で実行する。
/// </summary>
public sealed partial class OracleRuntime : RuntimeDefinition
{
    public const string Registry = "container-registry.oracle.com";
    public const string Repository = "database/free";
    public const string Tag = "latest-lite";
    public const string Image = Registry + "/" + Repository + ":" + Tag;
    public const string ContainerName = "langgenlab-oracle";
    public const string Pdb = "FREEPDB1";
    public const string LessonSchema = "LGL";

    public override string Key => "oracle";
    public override string Title => "Oracle AI Database Free（コンテナー）";
    public override string[] Languages => ["plsql"];
    public override string Provider => "Oracle（container-registry.oracle.com の公式イメージ）";
    public override string HomeUrl => "https://container-registry.oracle.com/";
    public override string SizeNote => "ダウンロード 約 900 MB・展開後 約 2.5 GB・動作中のメモリ 約 2 GB（Docker Desktop が必要）";
    public override string SystemTool => "docker";

    public override async Task<RuntimeRelease> GetLatestAsync(Downloader downloader, bool preview, CancellationToken ct)
    {
        var tokenJson = await downloader.GetStringAsync($"https://{Registry}/auth?service=Oracle%20Registry&scope=repository:{Repository}:pull", ct).ConfigureAwait(false);
        using var token = JsonDocument.Parse(tokenJson);
        var bearer = token.RootElement.GetProperty("token").GetString();

        async Task<string> Get(string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://{Registry}/v2/{Repository}/{path}");
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", bearer);
            request.Headers.Accept.ParseAdd("application/vnd.oci.image.index.v1+json");
            request.Headers.Accept.ParseAdd("application/vnd.docker.distribution.manifest.list.v2+json");
            using var response = await downloader.Client.SendAsync(request, ct).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        }

        var index = await Get("manifests/" + Tag).ConfigureAwait(false);
        var tags = await Get("tags/list").ConfigureAwait(false);
        return new RuntimeRelease
        {
            Version = VersionFromTags(tags),
            DownloadUrl = Image,
            HashAlgorithm = "",
            Hash = "sha256:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(index))),
            SourceUrl = $"https://{Registry}/ords/ocr/ba/database/free",
            Note = "イメージの取得は docker が digest（SHA-256）で検証する",
        };
    }

    /// <summary>「RDBMS_23.26.3.0.0DBRU_LINUX.X64_260704-lite」のようなタグのうち一番新しい RU の版（23.26.3.0.0）。</summary>
    public static string VersionFromTags(string tagsJson)
    {
        using var doc = JsonDocument.Parse(tagsJson);
        var versions = doc.RootElement.GetProperty("tags").EnumerateArray()
            .Select(t => RuTagRegex().Match(t.GetString() ?? ""))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value)
            .ToList();
        return versions.Count == 0 ? Tag : versions.OrderByDescending(v => v, Comparer<string>.Create(Models.VersionOrder.CompareNumbers)).First();
    }

    public override bool IsNewer(string candidate, string current) => Models.VersionOrder.CompareNumbers(candidate, current) > 0;

    /// <summary>Docker の版は Oracle の版ではないので、PC の版としては出さない（Docker があることは備考に出す）。</summary>
    public override async Task<ToolInfo> GetSystemAsync(ToolLocator tools, CancellationToken ct)
    {
        var docker = await tools.GetSystemAsync("docker", ct).ConfigureAwait(false);
        return new ToolInfo("oracle", null, "", docker.Found ? $"Docker {docker.Version} があります（Oracle はこのアプリが Docker で動かします）" : "Docker Desktop が見つかりません（先に Docker Desktop を入れてください）");
    }

    public override async Task<RuntimeManifest> InstallAsync(InstallContext ctx, RuntimeRelease release)
    {
        var docker = await Docker.EnsureEngineAsync(ctx.Tools, ctx.Progress, ctx.Cancellation).ConfigureAwait(false);
        ctx.Report($"docker pull {Image}（約 850 MB。回線によっては数十分〜数時間かかります。中止しても、取り終えた層は Docker が覚えていて次回はその続きから取ります）…");
        ctx.Report(await Docker.PullAsync(Image, ctx.Progress, ctx.Cancellation).ConfigureAwait(false));
        ctx.Report("学習用のコンテナーを作り直します（前のコンテナーの中身は消えます）…");
        await Docker.RunAsync(docker, ["rm", "-f", ContainerName], TimeSpan.FromMinutes(2), ctx.Cancellation).ConfigureAwait(false);
        var run = await Docker.RunAsync(docker, ["run", "-d", "--name", ContainerName, "-p", "127.0.0.1:15210:1521", Image], TimeSpan.FromMinutes(5), ctx.Cancellation).ConfigureAwait(false);
        if (run.ExitCode != 0)
        {
            throw new InvalidOperationException("コンテナーを起動できませんでした: " + run.Combined);
        }

        await WaitReadyAsync(docker, ctx.Progress, ctx.Cancellation).ConfigureAwait(false);
        ctx.Report($"学習用のスキーマ {LessonSchema} と例題の表（employees）を作っています…");
        var setup = await SqlPlusAsync(docker, SetupScript, TimeSpan.FromMinutes(5), ctx.Cancellation).ConfigureAwait(false);
        if (setup.ExitCode != 0 || setup.Combined.Contains("ORA-", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("学習用のスキーマを作れませんでした: " + setup.Combined);
        }

        var banner = await SqlPlusAsync(docker, "SET HEADING OFF FEEDBACK OFF LINESIZE 400\nSELECT banner_full FROM v$version;\nEXIT\n", TimeSpan.FromMinutes(2), ctx.Cancellation).ConfigureAwait(false);
        ctx.Report("動作確認: " + string.Join(' ', banner.StdOut.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim())));

        var home = Path.Combine(ctx.ToolsRoot, Key);
        Directory.CreateDirectory(home);
        var manifest = new RuntimeManifest
        {
            Key = Key,
            Version = release.Version,
            Root = home,
            InstalledAt = DateTime.Now,
            DownloadUrl = Image,
            Hash = release.Hash,
        };
        manifest.Save(ctx.ToolsRoot);
        return manifest;
    }

    /// <summary>コンテナーが動いていなければ起動し、「DATABASE IS READY TO USE!」が出るまで待つ。</summary>
    public static async Task EnsureRunningAsync(string docker, IProgress<RuntimeProgress>? progress, CancellationToken ct)
    {
        var state = await Docker.RunAsync(docker, ["inspect", "-f", "{{.State.Running}}", ContainerName], TimeSpan.FromMinutes(1), ct).ConfigureAwait(false);
        if (state.ExitCode != 0)
        {
            throw new InvalidOperationException("学習用の Oracle のコンテナーがありません。［実行環境］で「Oracle AI Database Free」を作成してください。");
        }

        if (!state.StdOut.Trim().Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            progress?.Report(new RuntimeProgress("Oracle のコンテナーを起動しています…"));
            await Docker.RunAsync(docker, ["start", ContainerName], TimeSpan.FromMinutes(2), ct).ConfigureAwait(false);
            await WaitReadyAsync(docker, progress, ct).ConfigureAwait(false);
        }
    }

    private static async Task WaitReadyAsync(string docker, IProgress<RuntimeProgress>? progress, CancellationToken ct)
    {
        var limit = DateTime.Now.AddMinutes(20);
        while (DateTime.Now < limit)
        {
            var logs = await Docker.RunAsync(docker, ["logs", "--tail", "40", ContainerName], TimeSpan.FromMinutes(1), ct).ConfigureAwait(false);
            if (logs.Combined.Contains("DATABASE IS READY TO USE", StringComparison.Ordinal))
            {
                var probe = await SqlPlusAsync(docker, "SET HEADING OFF FEEDBACK OFF\nSELECT 'OK' FROM dual;\nEXIT\n", TimeSpan.FromMinutes(1), ct).ConfigureAwait(false);
                if (probe.StdOut.Contains("OK", StringComparison.Ordinal))
                {
                    progress?.Report(new RuntimeProgress("データベースの準備ができました。"));
                    return;
                }
            }

            progress?.Report(new RuntimeProgress("データベースの起動を待っています…（初回は数分かかります）"));
            await Task.Delay(TimeSpan.FromSeconds(10), ct).ConfigureAwait(false);
        }

        throw new TimeoutException("データベースが 20 分以内に起動しませんでした。docker logs " + ContainerName + " で確かめてください。");
    }

    /// <summary>コンテナーの中の sqlplus に、OS 認証（/ as sysdba）でスクリプトを渡す（パスワードを使わない）。</summary>
    public static Task<ProcessResult> SqlPlusAsync(string docker, string script, TimeSpan timeout, CancellationToken ct) =>
        ProcessRunner.RunAsync(docker, ["exec", "-i", "-e", "NLS_LANG=AMERICAN_AMERICA.AL32UTF8", ContainerName, "sqlplus", "-s", "-L", "/ as sysdba"],
            Path.GetTempPath(), timeout, ct, standardInput: script);

    /// <summary>学習用のスキーマ LGL（パスワードの無いスキーマ専用アカウント）と、レッスンで使う例題の表。</summary>
    public const string SetupScript = """
        WHENEVER SQLERROR EXIT FAILURE
        SET FEEDBACK OFF
        ALTER SESSION SET CONTAINER = FREEPDB1;
        DECLARE
          n NUMBER;
        BEGIN
          SELECT COUNT(*) INTO n FROM dba_users WHERE username = 'LGL';
          IF n = 0 THEN
            -- lite 版のイメージには USERS 表領域が無いので、表領域は PDB の既定に任せる
            EXECUTE IMMEDIATE 'CREATE USER lgl NO AUTHENTICATION';
          END IF;
        END;
        /
        GRANT CREATE SESSION, CREATE TABLE, CREATE PROCEDURE, CREATE TYPE, CREATE VIEW, CREATE SEQUENCE, UNLIMITED TABLESPACE TO lgl;
        BEGIN
          EXECUTE IMMEDIATE 'DROP TABLE lgl.employees PURGE';
        EXCEPTION
          WHEN OTHERS THEN NULL;
        END;
        /
        CREATE TABLE lgl.employees (
          employee_id   NUMBER(6)    CONSTRAINT employees_pk PRIMARY KEY,
          last_name     VARCHAR2(25) NOT NULL,
          salary        NUMBER(8, 2),
          department_id NUMBER(4)
        );
        INSERT INTO lgl.employees VALUES (100, 'King',    24000, 90);
        INSERT INTO lgl.employees VALUES (120, 'Weiss',    8000, 50);
        INSERT INTO lgl.employees VALUES (121, 'Fripp',    8200, 50);
        INSERT INTO lgl.employees VALUES (122, 'Kaufling', 7900, 50);
        INSERT INTO lgl.employees VALUES (200, 'Whalen',   4400, 10);
        COMMIT;
        EXIT
        """;

    [GeneratedRegex(@"^RDBMS_(\d+\.\d+\.\d+\.\d+\.\d+)DBRU_LINUX\.X64_\d+-lite$")]
    private static partial Regex RuTagRegex();
}

/// <summary>Docker Desktop の CLI。エンジンが止まっていれば Docker Desktop を起動して待つ。</summary>
public static partial class Docker
{
    public static string? FindCli() =>
        ToolLocator.FindOnPath("docker.exe")
        ?? new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DockerDesktop", "resources", "bin", "docker.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Docker", "Docker", "resources", "bin", "docker.exe"),
        }.FirstOrDefault(File.Exists);

    public static string? FindDesktop() =>
        new[]
        {
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "DockerDesktop", "Docker Desktop.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Docker", "Docker", "Docker Desktop.exe"),
        }.FirstOrDefault(File.Exists);

    public static Task<ProcessResult> RunAsync(string docker, string[] args, TimeSpan timeout, CancellationToken ct) =>
        ProcessRunner.RunAsync(docker, args, Path.GetTempPath(), timeout, ct);

    /// <summary>
    /// イメージを取得する。docker pull のコマンドは画面に進み具合を出さないので、Docker Engine API（名前付きパイプ docker_engine の
    /// POST /images/create）を直接呼び、層ごとの「取った量 / 全体」を足し合わせて知らせる。時間の上限は設けず、中止で止める。
    /// </summary>
    public static async Task<string> PullAsync(string image, IProgress<RuntimeProgress>? progress, CancellationToken ct)
    {
        var colon = image.LastIndexOf(':');
        var (name, tag) = colon > image.LastIndexOf('/') ? (image[..colon], image[(colon + 1)..]) : (image, "latest");
        await using var pipe = new System.IO.Pipes.NamedPipeClientStream(".", "docker_engine", System.IO.Pipes.PipeDirection.InOut, System.IO.Pipes.PipeOptions.Asynchronous);
        await pipe.ConnectAsync(10000, ct).ConfigureAwait(false);
        var request = $"POST /images/create?fromImage={Uri.EscapeDataString(name)}&tag={Uri.EscapeDataString(tag)} HTTP/1.1\r\nHost: docker\r\nContent-Length: 0\r\nConnection: close\r\n\r\n";
        await pipe.WriteAsync(Encoding.ASCII.GetBytes(request), ct).ConfigureAwait(false);

        using var reader = new StreamReader(pipe, Encoding.UTF8);
        var status = await reader.ReadLineAsync(ct).ConfigureAwait(false) ?? "";
        if (!status.Contains(" 200 ", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("Docker にイメージの取得を頼めませんでした: " + status);
        }

        var layers = new Dictionary<string, (long Current, long Total, bool Done)>(StringComparer.Ordinal);
        var lastReport = DateTime.MinValue;
        var final = "";
        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            // 本文はチャンク形式なので、JSON の行（{ で始まる）だけを読む
            if (!line.StartsWith('{'))
            {
                continue;
            }

            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(line);
            }
            catch (JsonException)
            {
                // 1 つの JSON がチャンクの境目で分かれたときは、その行だけ読み飛ばす（進み具合の表示が 1 回減るだけ）
                continue;
            }

            using var _ = doc;
            var root = doc.RootElement;
            if (root.TryGetProperty("error", out var error))
            {
                throw new InvalidOperationException("イメージを取得できませんでした: " + error.GetString());
            }

            var text = root.TryGetProperty("status", out var s) ? s.GetString() ?? "" : "";
            if (root.TryGetProperty("id", out var idElement) && idElement.GetString() is { Length: 12 } id)
            {
                var layer = layers.GetValueOrDefault(id);
                if (text == "Downloading" && root.TryGetProperty("progressDetail", out var detail) && detail.TryGetProperty("current", out var current) && detail.TryGetProperty("total", out var total))
                {
                    layer = (current.GetInt64(), total.GetInt64(), false);
                }
                else if (text is "Download complete" or "Already exists" or "Pull complete")
                {
                    layer = (layer.Total, layer.Total, true);
                }

                layers[id] = layer;
            }
            else if (text.Length > 0)
            {
                final = text;
            }

            if (DateTime.Now - lastReport > TimeSpan.FromSeconds(1) && layers.Count > 0)
            {
                lastReport = DateTime.Now;
                long done = layers.Values.Sum(l => l.Current), all = layers.Values.Sum(l => l.Total);
                progress?.Report(new RuntimeProgress(
                    $"イメージを取得中 {done / 1048576:N0} / {all / 1048576:N0} MB（{layers.Count} 層のうち {layers.Values.Count(l => l.Done)} 層完了）",
                    all > 0 ? (double)done / all : null,
                    Transient: true));
            }
        }

        if (!final.Contains("Downloaded newer image", StringComparison.Ordinal) && !final.Contains("Image is up to date", StringComparison.Ordinal) && !final.StartsWith("Digest", StringComparison.Ordinal))
        {
            throw new InvalidOperationException("イメージの取得が途中で終わりました（" + (final.Length > 0 ? final : "理由不明") + "）。もう一度［作成］すると、取り終えた層の続きから取ります。");
        }

        return final;
    }

    public static async Task<bool> IsEngineRunningAsync(string docker, CancellationToken ct) =>
        (await RunAsync(docker, ["info", "--format", "{{.ServerVersion}}"], TimeSpan.FromSeconds(30), ct).ConfigureAwait(false)).ExitCode == 0;

    public static async Task<string> EnsureEngineAsync(ToolLocator tools, IProgress<RuntimeProgress>? progress, CancellationToken ct)
    {
        var docker = FindCli() ?? throw new InvalidOperationException("Docker が見つかりません。Oracle AI Database Free を動かすには Docker Desktop（docs.docker.com）が必要です。");
        if (await IsEngineRunningAsync(docker, ct).ConfigureAwait(false))
        {
            return docker;
        }

        var desktop = FindDesktop() ?? throw new InvalidOperationException("Docker のエンジンが動いておらず、Docker Desktop も見つかりません。");
        await CleanStaleSocketsAsync(progress, ct).ConfigureAwait(false);
        progress?.Report(new RuntimeProgress("Docker Desktop を起動しています（低スペックの PC では 1〜3 分かかります）…"));
        var started = DateTime.Now;
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(desktop) { UseShellExecute = true });
        var limit = DateTime.Now.AddMinutes(6);
        while (DateTime.Now < limit)
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
            if (await IsEngineRunningAsync(docker, ct).ConfigureAwait(false))
            {
                progress?.Report(new RuntimeProgress("Docker のエンジンが動き始めました。"));
                return docker;
            }

            if (StartupError(started) is { } error)
            {
                throw new InvalidOperationException(error);
            }
        }

        throw new TimeoutException("Docker のエンジンが 6 分以内に起動しませんでした。Docker Desktop の画面を確かめてください。");
    }

    /// <summary>
    /// Docker Desktop が動いていないときに、前回の Docker が残した通信用のファイル（AF_UNIX ソケット。Docker\run の中と
    /// docker-secrets-engine\*.sock）を片付ける。残っていると Docker Desktop は起動時に消そうとして失敗し、止まってしまう。
    /// この種のファイルは Windows からは消せない（エラー 1920）ことがあるので、そのときは Docker 自身の WSL ディストリビューション
    /// （docker-desktop）の中から消す。Docker Desktop が動いている間は触らない。
    /// </summary>
    public static async Task CleanStaleSocketsAsync(IProgress<RuntimeProgress>? progress, CancellationToken ct)
    {
        if (System.Diagnostics.Process.GetProcessesByName("Docker Desktop").Length > 0 || System.Diagnostics.Process.GetProcessesByName("com.docker.backend").Length > 0)
        {
            return;
        }

        var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var candidates = new List<string>();
        var run = Path.Combine(local, "Docker", "run");
        if (Directory.Exists(run))
        {
            candidates.AddRange(Directory.GetFiles(run));
        }

        var secrets = Path.Combine(local, "docker-secrets-engine");
        if (Directory.Exists(secrets))
        {
            candidates.AddRange(Directory.GetFiles(secrets, "*.sock"));
        }

        var stuck = new List<string>();
        foreach (var file in candidates.Where(f => File.GetAttributes(f).HasFlag(FileAttributes.ReparsePoint)))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                stuck.Add(file);
            }
        }

        if (stuck.Count == 0)
        {
            return;
        }

        progress?.Report(new RuntimeProgress($"前回の Docker が残した通信用のファイル {stuck.Count} 個を、Windows から消せないため WSL（docker-desktop）の中から片付けています…"));
        var wsl = Path.Combine(Environment.SystemDirectory, "wsl.exe");
        await ProcessRunner.RunAsync(wsl, ["-d", "docker-desktop", "-e", "sh", "-c", "for f in \"$@\"; do rm -f \"$(wslpath \"$f\")\"; done", "sh", .. stuck],
            Path.GetTempPath(), TimeSpan.FromMinutes(2), ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Docker Desktop が起動に失敗すると %LOCALAPPDATA%\Docker\backend.error.json に理由を書いて、画面で止まる。
    /// 待ち続けずに、その理由（と、分かっている直し方）を返す。
    /// </summary>
    public static string? StartupError(DateTime since)
    {
        var path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Docker", "backend.error.json");
        if (!File.Exists(path) || File.GetLastWriteTime(path) < since.AddSeconds(-2))
        {
            return null;
        }

        string text;
        try
        {
            text = File.ReadAllText(path);
        }
        catch (IOException)
        {
            return null;
        }

        var description = DescriptionRegex().Match(text) is { Success: true } m ? m.Groups[1].Value.Replace("\\\"", "\"", StringComparison.Ordinal) : "（理由は Docker Desktop の画面を見てください）";
        var message = "Docker Desktop が起動に失敗しました: " + description;
        if (description.Contains("unix://", StringComparison.Ordinal) && description.Contains("cannot be accessed by the system", StringComparison.Ordinal))
        {
            message += "\n\n前回の Docker が残した通信用のファイル（AF_UNIX ソケット）を、Windows から消せない状態です。" +
                       "Docker Desktop を終了してから、WSL の中で（例: wsl -e sh -c \"find /mnt/c/Users/<ユーザー>/AppData/Local/Docker /mnt/c/Users/<ユーザー>/AppData/Local/docker-secrets-engine -type s -delete\"）" +
                       "そのファイルを消し、もう一度お試しください。";
        }

        return message;
    }

    [GeneratedRegex(@"""description"":""((?:[^""\\]|\\.)*)""")]
    private static partial Regex DescriptionRegex();
}
