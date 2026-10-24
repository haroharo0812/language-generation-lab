using System.Text.RegularExpressions;

namespace LangGenLab.Core.Generation;

/// <summary>このPCに入っている公式ツールの場所と版。</summary>
public sealed record ToolInfo(string Name, string? Path, string Version, string Note)
{
    public bool Found => Path is not null;

    /// <summary>このアプリ専用のフォルダー（tools）に入れたものか。false なら PC に入っているもの。</summary>
    public bool Managed { get; init; }

    public string Origin => !Found ? "" : Managed ? "アプリ専用" : "PC";
}

/// <summary>
/// 公式ツールを探す。まず「実行環境」画面でこのアプリ専用に入れたもの（tools\&lt;key&gt;\current.json）を見て、
/// 無ければ PC に入っているもの（PATH・よく入る場所）を使う。
/// 版の確認はツールを実際に起動するので、結果を覚えておく（低スペックの PC で何度も起動しないため）。
/// </summary>
public sealed partial class ToolLocator
{
    private readonly Dictionary<string, ToolInfo> _cache = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _lock = new(1, 1);

    public ToolLocator(string? dataDirectory = null)
    {
        DataDirectory = dataDirectory ?? DefaultDataDirectory;
    }

    /// <summary>作業用のフォルダー（%LOCALAPPDATA%\LangGenLab）。長いパスを避けるため短い場所にする。</summary>
    public static string DefaultDataDirectory { get; } =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "LangGenLab");

    public string DataDirectory { get; }

    public string WorkDirectory(string langCode)
    {
        var dir = System.IO.Path.Combine(DataDirectory, "work", langCode);
        Directory.CreateDirectory(dir);
        return dir;
    }

    /// <summary>このアプリ専用の実行環境を入れる場所。</summary>
    public string ToolsRoot => System.IO.Path.Combine(DataDirectory, "tools");

    public string TypeScriptToolDirectory => System.IO.Path.Combine(ToolsRoot, "typescript");

    public void Forget(string name)
    {
        _cache.Remove(name);
        _cache.Remove("pc:" + name);
    }

    /// <summary>実行環境を入れ直したので、覚えていた場所と版をすべて忘れる。</summary>
    public void ForgetAll()
    {
        _cache.Clear();
    }

    /// <summary>アプリが使うツール（アプリ専用に入れたものがあればそちら）。</summary>
    public Task<ToolInfo> GetAsync(string name, CancellationToken cancellationToken = default) => GetCachedAsync(name, includeManaged: true, cancellationToken);

    /// <summary>PC に入っているツールだけを見る（「実行環境」画面の「PC の版」）。</summary>
    public Task<ToolInfo> GetSystemAsync(string name, CancellationToken cancellationToken = default) => GetCachedAsync(name, includeManaged: false, cancellationToken);

    private async Task<ToolInfo> GetCachedAsync(string name, bool includeManaged, CancellationToken cancellationToken)
    {
        var key = includeManaged ? name : "pc:" + name;
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_cache.TryGetValue(key, out var cached))
            {
                return cached;
            }
        }
        finally
        {
            _lock.Release();
        }

        // fsc は dotnet を探すので、ロックの外で探す（同じロックを二重に取らないため）
        var info = await LocateAsync(name, includeManaged, cancellationToken).ConfigureAwait(false);
        await _lock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            _cache[key] = info;
            return info;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>このアプリ専用に入れた実行環境の中の、そのツールの実行ファイル（無ければ null）。</summary>
    public string? ManagedPath(string name)
    {
        string? Under(string key, params string[] relative)
        {
            var manifest = Environments.RuntimeManifest.Load(ToolsRoot, key);
            return manifest is null ? null : Existing(System.IO.Path.Combine([manifest.Root, .. relative]));
        }

        return name switch
        {
            "dotnet" => Under("dotnet", "dotnet.exe"),
            "java" or "javac" or "javap" => Under("java", "bin", name + ".exe"),
            "python" => Under("python", "python.exe"),
            "pwsh" => Under("pwsh", "pwsh.exe"),
            "node" => Under("node", "node.exe"),
            "npm" => Under("node", "npm.cmd"),
            "tsc" => Existing(System.IO.Path.Combine(TypeScriptToolDirectory, "node_modules", ".bin", "tsc.cmd")),
            "go" => Under("go", "bin", "go.exe"),
            "rustc" => Environments.RuntimeManifest.Load(ToolsRoot, "rust") is { } rust ? Environments.RustRuntime.FindRustc(rust.Root, rust.IsPreview ? "beta" : "stable") : null,
            "ruby" => Under("ruby", "bin", "ruby.exe"),
            "php" => Under("php", "php.exe"),
            _ => null,
        };
    }

    private async Task<ToolInfo> LocateAsync(string name, bool includeManaged, CancellationToken ct)
    {
        var managed = includeManaged ? ManagedPath(name) : null;
        if (managed is not null)
        {
            var found = name == "npm"
                ? new ToolInfo(name, managed, "", "")
                : await Versioned(name, managed, VersionArgs(name), ct).ConfigureAwait(false);
            if (found.Found)
            {
                return found with { Managed = true };
            }
        }

        switch (name)
        {
            case "dotnet":
            {
                var path = FindOnPath("dotnet.exe") ?? Existing(@"C:\Program Files\dotnet\dotnet.exe");
                return await Versioned(name, path, VersionArgs(name), ct).ConfigureAwait(false);
            }

            case "fsc":
            {
                // F# コンパイラーは .NET SDK に入っている。アプリ専用の SDK があればそちらを使う
                var dotnet = await LocateAsync("dotnet", includeManaged, ct).ConfigureAwait(false);
                var fsc = dotnet.Path is null ? null : FindFsc(System.IO.Path.GetDirectoryName(dotnet.Path)!);
                return fsc is null
                    ? new ToolInfo(name, null, "", ".NET SDK が見つかりません（F# コンパイラーは SDK に入っています）")
                    : new ToolInfo(name, fsc, "SDK " + new DirectoryInfo(System.IO.Path.GetDirectoryName(System.IO.Path.GetDirectoryName(fsc)!)!).Name, "") { Managed = dotnet.Managed };
            }

            case "javac":
            case "javap":
            case "java":
            {
                var path = FindOnPath(name + ".exe") ?? FromJavaHome(name + ".exe");
                return await Versioned(name, path, VersionArgs(name), ct).ConfigureAwait(false);
            }

            case "python":
            {
                var path = FindOnPath("python.exe");
                if (path is not null && path.Contains("WindowsApps", StringComparison.OrdinalIgnoreCase))
                {
                    // Microsoft Store の「入れてください」と案内するだけの python.exe は除く
                    path = null;
                }

                return await Versioned(name, path, VersionArgs(name), ct).ConfigureAwait(false);
            }

            case "pwsh":
            {
                var path = FindOnPath("pwsh.exe") ?? Existing(@"C:\Program Files\PowerShell\7\pwsh.exe");
                return await Versioned(name, path, VersionArgs(name), ct).ConfigureAwait(false);
            }

            case "node":
            {
                var path = FindOnPath("node.exe") ?? Existing(@"C:\Program Files\nodejs\node.exe");
                return await Versioned(name, path, VersionArgs(name), ct).ConfigureAwait(false);
            }

            case "npm":
            {
                var path = FindOnPath("npm.cmd") ?? Existing(@"C:\Program Files\nodejs\npm.cmd");
                return new ToolInfo(name, path, "", path is null ? "Node.js（npm）が見つかりません" : "");
            }

            case "tsc":
                return await Versioned(name, FindOnPath("tsc.cmd"), VersionArgs(name), ct).ConfigureAwait(false);
            case "go":
            case "rustc":
            case "ruby":
            case "php":
                return await Versioned(name, FindOnPath(name + ".exe"), VersionArgs(name), ct).ConfigureAwait(false);
            case "docker":
                return await Versioned(name, Environments.Docker.FindCli(), VersionArgs(name), ct).ConfigureAwait(false);
            default:
                return new ToolInfo(name, null, "", "未知のツール");
        }
    }

    private static string[] VersionArgs(string name) => name switch
    {
        "java" or "javac" or "javap" => ["-version"],
        "pwsh" => ["-NoLogo", "-NoProfile", "-Command", "$PSVersionTable.PSVersion.ToString()"],
        "go" => ["version"],
        _ => ["--version"],
    };

    private static async Task<ToolInfo> Versioned(string name, string? path, string[] args, CancellationToken ct)
    {
        if (path is null)
        {
            return new ToolInfo(name, null, "", "このPCに見つかりません");
        }

        try
        {
            var result = await ProcessRunner.RunAsync(path, args, System.IO.Path.GetTempPath(), TimeSpan.FromSeconds(30), ct).ConfigureAwait(false);
            var text = result.Combined;
            var m = VersionRegex().Match(text);
            return new ToolInfo(name, path, m.Success ? m.Value : text.Split('\n')[0].Trim(), "");
        }
        catch (System.ComponentModel.Win32Exception ex)
        {
            return new ToolInfo(name, null, "", "起動できません: " + ex.Message);
        }
    }

    /// <summary>.NET SDK のフォルダーから、いちばん新しい SDK の F# コンパイラー（FSharp\fsc.dll）を探す。</summary>
    public static string? FindFsc(string dotnetRoot)
    {
        var sdkRoot = System.IO.Path.Combine(dotnetRoot, "sdk");
        if (!Directory.Exists(sdkRoot))
        {
            return null;
        }

        return Directory.GetDirectories(sdkRoot)
            .OrderByDescending(d => Version.TryParse(System.IO.Path.GetFileName(d).Split('-')[0], out var v) ? v : new Version(0, 0))
            .Select(d => System.IO.Path.Combine(d, "FSharp", "fsc.dll"))
            .FirstOrDefault(File.Exists);
    }

    /// <summary>参照アセンブリ（packs\Microsoft.NETCore.App.Ref\&lt;版&gt;\ref\net&lt;版&gt;）のうち、いちばん新しいもの。</summary>
    public static string? FindReferenceAssemblies(string dotnetRoot)
    {
        var packs = System.IO.Path.Combine(dotnetRoot, "packs", "Microsoft.NETCore.App.Ref");
        if (!Directory.Exists(packs))
        {
            return null;
        }

        foreach (var version in Directory.GetDirectories(packs).OrderByDescending(d => Version.TryParse(System.IO.Path.GetFileName(d).Split('-')[0], out var v) ? v : new Version(0, 0)))
        {
            var refDir = Directory.GetDirectories(System.IO.Path.Combine(version, "ref")).OrderByDescending(d => d, StringComparer.Ordinal).FirstOrDefault();
            if (refDir is not null && File.Exists(System.IO.Path.Combine(refDir, "System.Runtime.dll")))
            {
                return refDir;
            }
        }

        return null;
    }

    public static string? FindOnPath(string fileName)
    {
        var path = Environment.GetEnvironmentVariable("PATH") ?? "";
        foreach (var dir in path.Split(System.IO.Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                var candidate = System.IO.Path.Combine(dir.Trim('"'), fileName);
                if (File.Exists(candidate))
                {
                    return candidate;
                }
            }
            catch (ArgumentException)
            {
                // PATH に不正な文字を含む項目があっても飛ばす
            }
        }

        return null;
    }

    private static string? FromJavaHome(string fileName)
    {
        var home = Environment.GetEnvironmentVariable("JAVA_HOME");
        return home is null ? null : Existing(System.IO.Path.Combine(home, "bin", fileName));
    }

    private static string? Existing(string path) => File.Exists(path) ? path : null;

    [GeneratedRegex(@"\d+\.\d+(?:\.\d+)*(?:[-+][0-9A-Za-z.]+)?")]
    private static partial Regex VersionRegex();
}
