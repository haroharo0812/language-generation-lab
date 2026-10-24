using System.Text.Json;

namespace LangGenLab.Core.Environments;

/// <summary>公式の配布元で見つけた「入れられる版」1 つ。</summary>
public sealed record RuntimeRelease
{
    public required string Version { get; init; }

    /// <summary>ダウンロードする公式のファイル（コンテナーの場合はイメージ名）。</summary>
    public required string DownloadUrl { get; init; }

    public string FileName { get; init; } = "";

    /// <summary>"SHA256" か "SHA512"。空なら公式の仕組み（npm の integrity・rustup・docker の digest）で検証する。</summary>
    public string HashAlgorithm { get; init; } = "";

    public string Hash { get; init; } = "";

    public long Size { get; init; }

    public bool IsPreview { get; init; }

    /// <summary>版を確かめた公式のページ（画面に出す）。</summary>
    public string SourceUrl { get; init; } = "";

    public string Note { get; init; } = "";
}

/// <summary>このアプリ専用のフォルダーに入れた実行環境の記録（tools\&lt;key&gt;\current.json）。</summary>
public sealed record RuntimeManifest
{
    public required string Key { get; init; }
    public required string Version { get; init; }

    /// <summary>実行ファイルの木の根（zip の中の最上位のフォルダーを外した場所）。</summary>
    public required string Root { get; init; }

    public DateTime InstalledAt { get; init; }
    public string DownloadUrl { get; init; } = "";
    public string Hash { get; init; } = "";
    public bool IsPreview { get; init; }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    public static RuntimeManifest? Load(string toolsRoot, string key)
    {
        var path = PathOf(toolsRoot, key);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            var manifest = JsonSerializer.Deserialize<RuntimeManifest>(File.ReadAllText(path), Options);
            return manifest is not null && Directory.Exists(manifest.Root) ? manifest : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void Save(string toolsRoot)
    {
        var path = PathOf(toolsRoot, Key);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Options));
    }

    public static string PathOf(string toolsRoot, string key) => Path.Combine(toolsRoot, key, "current.json");
}

/// <summary>実行環境 1 つの状態（画面の一覧の 1 行）。</summary>
public sealed record RuntimeStatus
{
    public required RuntimeDefinition Definition { get; init; }

    /// <summary>PC に入っているもの（PATH・既定の場所）。</summary>
    public string? SystemVersion { get; init; }

    public string? SystemPath { get; init; }

    /// <summary>このアプリ専用に入れたもの。</summary>
    public RuntimeManifest? Managed { get; init; }

    /// <summary>公式の最新版（確認していなければ null）。</summary>
    public RuntimeRelease? Latest { get; init; }

    public string LatestError { get; init; } = "";

    /// <summary>アプリが実際に使う版（アプリ専用があればそちら）。</summary>
    public string? InUseVersion => Managed?.Version ?? SystemVersion;

    public string InUseOrigin => Managed is not null ? "アプリ専用" : SystemVersion is not null ? "PC に導入済み" : "";

    public bool IsInstalled => InUseVersion is not null;

    /// <summary>公式の最新版のほうが新しい（＝最新化できる）。</summary>
    public bool CanUpdate => Latest is not null && IsInstalled && Definition.IsNewer(Latest.Version, InUseVersion!);

    public string StateText =>
        !IsInstalled ? "未導入（作成できます）"
        : Latest is null ? (LatestError.Length > 0 ? "最新版を確認できませんでした" : "導入済み（最新版は未確認）")
        : CanUpdate ? $"更新があります（{Latest.Version}）"
        : "最新です";
}

/// <summary>導入・最新化の進み具合。Transient はダウンロード中の途中経過（画面の 1 行に上書きし、記録には残さない）。</summary>
public sealed record RuntimeProgress(string Message, double? Fraction = null, bool Transient = false);
