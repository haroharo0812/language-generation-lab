using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace LangGenLab.Core.Environments;

/// <summary>公式の配布物のダウンロード・ハッシュの照合・展開。</summary>
public sealed class Downloader : IDisposable
{
    private readonly HttpClient _client;

    public Downloader()
    {
        _client = new HttpClient(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate })
        {
            Timeout = TimeSpan.FromMinutes(30),
        };
        _client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("LangGenLab", "1.1"));
    }

    public HttpClient Client => _client;

    public async Task<string> GetStringAsync(string url, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        if (url.StartsWith("https://api.github.com/", StringComparison.Ordinal))
        {
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        }

        using var response = await _client.SendAsync(request, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
    }

    /// <summary>ファイルへ保存する。進み具合（割合）を知らせる。</summary>
    public async Task DownloadAsync(string url, string path, IProgress<RuntimeProgress>? progress, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var response = await _client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength ?? 0;
        await using var source = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        await using var target = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        var buffer = new byte[1 << 16];
        long done = 0;
        var watch = Stopwatch.StartNew();
        var lastReport = 0L;
        int read;
        while ((read = await source.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
        {
            await target.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
            done += read;
            if (watch.ElapsedMilliseconds - lastReport > 500)
            {
                lastReport = watch.ElapsedMilliseconds;
                var speed = done / Math.Max(0.5, watch.Elapsed.TotalSeconds) / 1024 / 1024;
                progress?.Report(new RuntimeProgress(
                    total > 0 ? $"ダウンロード中 {done / 1024 / 1024:N0} / {total / 1024 / 1024:N0} MB（{speed:N1} MB/秒）" : $"ダウンロード中 {done / 1024 / 1024:N0} MB",
                    total > 0 ? (double)done / total : null,
                    Transient: true));
            }
        }

        progress?.Report(new RuntimeProgress($"ダウンロード完了 {done / 1024 / 1024:N0} MB", 1));
    }

    /// <summary>公式が公開しているハッシュと照合する。合わなければ例外（改ざん・壊れたダウンロードを使わない）。</summary>
    public static async Task VerifyAsync(string path, string algorithm, string expected, CancellationToken ct)
    {
        await using var stream = File.OpenRead(path);
        byte[] hash = algorithm.ToUpperInvariant() switch
        {
            "SHA512" => await SHA512.HashDataAsync(stream, ct).ConfigureAwait(false),
            "SHA256" => await SHA256.HashDataAsync(stream, ct).ConfigureAwait(false),
            _ => throw new InvalidOperationException("未対応のハッシュの種類です: " + algorithm),
        };
        var actual = Convert.ToHexStringLower(hash);
        if (!string.Equals(actual, expected.Trim().ToLowerInvariant(), StringComparison.Ordinal))
        {
            throw new InvalidDataException($"ハッシュが一致しません（{algorithm}）。期待 {expected[..Math.Min(16, expected.Length)]}…、実際 {actual[..16]}…。ダウンロードしたファイルは使いません。");
        }
    }

    /// <summary>
    /// 展開する。zip は .NET の機能で、7z は Windows に入っている tar.exe（libarchive）で展開する。
    /// 展開した中身が最上位のフォルダー 1 つだけなら、その中を根として返す。
    /// </summary>
    public static async Task<string> ExtractAsync(string archive, string destination, CancellationToken ct)
    {
        if (Directory.Exists(destination))
        {
            Directory.Delete(destination, recursive: true);
        }

        Directory.CreateDirectory(destination);
        if (archive.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await Task.Run(() => ZipFile.ExtractToDirectory(archive, destination, overwriteFiles: true), ct).ConfigureAwait(false);
        }
        else
        {
            var tar = Path.Combine(Environment.SystemDirectory, "tar.exe");
            var result = await Generation.ProcessRunner.RunAsync(tar, ["-xf", archive, "-C", destination], destination, TimeSpan.FromMinutes(20), ct).ConfigureAwait(false);
            if (result.ExitCode != 0)
            {
                throw new InvalidOperationException("展開に失敗しました（tar）: " + result.Combined);
            }
        }

        var entries = Directory.GetFileSystemEntries(destination);
        return entries.Length == 1 && Directory.Exists(entries[0]) ? entries[0] : destination;
    }

    public void Dispose() => _client.Dispose();
}
