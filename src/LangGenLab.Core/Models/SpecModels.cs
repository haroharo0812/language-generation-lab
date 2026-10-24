namespace LangGenLab.Core.Models;

/// <summary>定義の種類。DB の表と 1 対 1。</summary>
public enum RecordKind
{
    /// <summary>キーワード・演算子など、字句の定義（m_spec_item）。</summary>
    Item,

    /// <summary>版（m_version）。</summary>
    Version,

    /// <summary>版ごとの機能（m_feature）。</summary>
    Feature,
}

/// <summary>字句の定義の区分。公式ページの分け方に合わせて、この 5 つに寄せる。</summary>
public static class SpecCategory
{
    public const string Reserved = "予約語";
    public const string Contextual = "文脈キーワード";
    public const string Future = "将来の予約";
    public const string Operator = "演算子・区切り";
    public const string Released = "予約を解除";

    public static readonly string[] All = [Reserved, Contextual, Future, Operator, Released];
}

/// <summary>取得元から読み取った 1 件。種類ごとに使う項目が違う。</summary>
public sealed record SpecRecord
{
    public required RecordKind Kind { get; init; }
    public required string LangCode { get; init; }

    /// <summary>Item: 区分。Feature: 版。Version: 空。</summary>
    public string Category { get; init; } = "";

    /// <summary>Item: 語。Version: 版。Feature: 機能名。</summary>
    public required string Key { get; init; }

    /// <summary>Item: 説明。Version: 公開日（yyyy-MM-dd、分からなければ空）。Feature: 説明。</summary>
    public string Value { get; init; } = "";

    /// <summary>Version だけ: 安定版・プレビュー・LTS など。</summary>
    public string Channel { get; init; } = "";

    public string DocUrl { get; init; } = "";

    /// <summary>Version だけ: 対応する製品など（「.NET 10 and Visual Studio 2026」など）。</summary>
    public string Detail { get; init; } = "";

    /// <summary>
    /// 差分の判定に使う「中身」。説明文の細かな言い回しの変化までは差分にしない
    /// （公式ページの文言の手直しのたびに「変更」が出ると、本当の仕様の変化が埋もれるため）。
    /// </summary>
    public string CompareText => Kind switch
    {
        RecordKind.Version => Value + "|" + Channel,
        _ => "",
    };

    public string Identity => Kind switch
    {
        RecordKind.Item => $"{LangCode}|{Category}|{Key}",
        RecordKind.Feature => $"{LangCode}|{Category}|{Key}",
        _ => $"{LangCode}|{Key}",
    };
}

/// <summary>DB に入っている字句の定義。</summary>
public sealed record SpecItem(
    long Id,
    string LangCode,
    string Category,
    string Term,
    string Summary,
    string DocUrl,
    string SourceCode,
    DateTime FirstSeenAt,
    DateTime UpdatedAt);

public sealed record VersionInfo(
    string LangCode,
    string Version,
    DateTime? ReleasedOn,
    string Channel,
    string DocUrl,
    string SourceCode)
{
    public string Detail { get; init; } = "";
}

public sealed record FeatureInfo(
    string LangCode,
    string Version,
    string Title,
    string DocUrl,
    string SourceCode)
{
    public string Summary { get; init; } = "";
}

/// <summary>差分の種類。</summary>
public static class ChangeType
{
    public const string Added = "追加";
    public const string Removed = "削除";
    public const string Changed = "変更";
    public const string Moved = "区分変更";
    public const string Initial = "初期登録";
}

/// <summary>取得して見つかった差分 1 件（t_diff）。反映するまでは定義を変えない。</summary>
public sealed record DiffEntry
{
    public long Id { get; init; }
    public long RunId { get; init; }
    public required string SourceCode { get; init; }
    public required string LangCode { get; init; }
    public required RecordKind Kind { get; init; }
    public required string ChangeType { get; init; }
    public string Category { get; init; } = "";
    public required string Key { get; init; }
    public string OldValue { get; init; } = "";
    public string NewValue { get; init; } = "";

    /// <summary>反映するときに使う、新しい側の中身（削除なら空）。</summary>
    public SpecRecord? NewRecord { get; init; }

    /// <summary>区分変更・削除のとき、元の区分。</summary>
    public string OldCategory { get; init; } = "";

    /// <summary>反映を止めている理由（取得結果が少なすぎる等）。空なら反映できる。</summary>
    public string BlockedReason { get; init; } = "";

    public bool Applied { get; init; }
    public DateTime? AppliedAt { get; init; }
}

/// <summary>1 回の取得（t_fetch_run）。</summary>
public sealed record FetchRun(
    long Id,
    DateTime StartedAt,
    DateTime? FinishedAt,
    string TriggeredBy,
    int SourceCount,
    int OkCount,
    int FailCount,
    int DiffCount,
    int AppliedCount,
    string Note);

/// <summary>取得元 1 つ分の結果（t_fetch_result）。</summary>
public sealed record FetchResult
{
    public long RunId { get; init; }
    public required string SourceCode { get; init; }
    public required bool Success { get; init; }
    public int HttpStatus { get; init; }
    public long Bytes { get; init; }
    public string Sha256 { get; init; } = "";
    public int ItemCount { get; init; }
    public long ElapsedMs { get; init; }
    public string Message { get; init; } = "";
    public bool ContentChanged { get; init; }
    public DateTime FetchedAt { get; init; }
}

/// <summary>反映した変更の記録（t_change_history）。</summary>
public sealed record HistoryEntry(
    long Id,
    DateTime ChangedAt,
    long? RunId,
    string LangCode,
    RecordKind Kind,
    string ChangeType,
    string Category,
    string Key,
    string OldValue,
    string NewValue,
    string SourceCode,
    string ChangedBy);

/// <summary>取得元の状態（m_source + 直近の結果）。</summary>
public sealed record SourceStatus(
    string Code,
    string LangCode,
    string Title,
    string Url,
    string KindLabel,
    bool Enabled,
    DateTime? LastFetchedAt,
    bool? LastSuccess,
    int LastCount,
    string LastMessage,
    string LastSha256);

/// <summary>画面上端の帯に出す、定義の状態のまとめ。</summary>
public sealed record DefinitionSummary(
    int LanguageCount,
    int ItemCount,
    int VersionCount,
    int FeatureCount,
    int SourceCount,
    DateTime? LastFetchedAt,
    DateTime? LastAppliedAt,
    int PendingDiffCount,
    int LastRunFailCount,
    string SeedLabel);
