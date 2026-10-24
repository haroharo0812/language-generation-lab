using System.Diagnostics;
using System.Text;

namespace LangGenLab.Core.Generation;

public sealed record ProcessResult(int ExitCode, string StdOut, string StdErr, long ElapsedMs, bool TimedOut, string CommandLine)
{
    public string Combined => (StdOut + (StdErr.Length > 0 ? "\n" + StdErr : "")).Trim();
}

/// <summary>外部のツール（javac・python・pwsh・tsc など）を呼ぶ。時間切れなら止める。</summary>
public static class ProcessRunner
{
    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

    static ProcessRunner()
    {
        // 日本語版 Windows のコンソールは既定で CP932（Shift_JIS）。それで出力するツールを読むために登録する
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
    }

    public static async Task<ProcessResult> RunAsync(
        string fileName,
        IEnumerable<string> arguments,
        string workingDirectory,
        TimeSpan timeout,
        CancellationToken cancellationToken,
        IDictionary<string, string>? environment = null,
        string? standardInput = null)
    {
        var info = new ProcessStartInfo
        {
            FileName = fileName,
            WorkingDirectory = workingDirectory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = standardInput is not null,
        };
        foreach (var argument in arguments)
        {
            info.ArgumentList.Add(argument);
        }

        if (environment is not null)
        {
            foreach (var (key, value) in environment)
            {
                info.Environment[key] = value;
            }
        }

        var commandLine = Path.GetFileName(fileName) + " " + string.Join(' ', info.ArgumentList.Select(a => a.Contains(' ', StringComparison.Ordinal) ? "\"" + a + "\"" : a));
        var watch = Stopwatch.StartNew();
        using var process = new Process { StartInfo = info };
        process.Start();

        // 出力はバイトのまま受け取り、あとで文字コードを判定する（UTF-8 で出すツールと CP932 で出すツールが混在するため）
        var stdoutTask = ReadAllAsync(process.StandardOutput.BaseStream);
        var stderrTask = ReadAllAsync(process.StandardError.BaseStream);
        if (standardInput is not null)
        {
            var bytes = Encoding.UTF8.GetBytes(standardInput);
            await process.StandardInput.BaseStream.WriteAsync(bytes, cancellationToken).ConfigureAwait(false);
            process.StandardInput.Close();
        }

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);
        var timedOut = false;
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            timedOut = !cancellationToken.IsCancellationRequested;
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // すでに終わっている
            }

            if (!timedOut)
            {
                throw;
            }
        }

        var stdout = Decode(await stdoutTask.ConfigureAwait(false));
        var stderr = Decode(await stderrTask.ConfigureAwait(false));
        return new ProcessResult(timedOut ? -1 : process.ExitCode, stdout, stderr, watch.ElapsedMilliseconds, timedOut, commandLine);
    }

    private static async Task<byte[]> ReadAllAsync(Stream stream)
    {
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer).ConfigureAwait(false);
        return buffer.ToArray();
    }

    /// <summary>UTF-8 として正しければ UTF-8、そうでなければ CP932 として読む。</summary>
    public static string Decode(byte[] bytes)
    {
        try
        {
            return StrictUtf8.GetString(bytes).TrimStart('﻿').Replace("\r\n", "\n", StringComparison.Ordinal);
        }
        catch (DecoderFallbackException)
        {
            return Encoding.GetEncoding(932).GetString(bytes).Replace("\r\n", "\n", StringComparison.Ordinal);
        }
    }
}
