namespace LangGenLab.Core.Models;

/// <summary>言語を提供している主体。画面の色分けと「全体図」の列に使う。</summary>
public enum Vendor
{
    Microsoft,
    Oracle,
    Oss,
}

/// <summary>ソースの「かたまり」をどう書く言語か。本アプリの簡易構造解析の切り替えに使う。</summary>
public enum BlockStyle
{
    /// <summary>{ } で囲む（C#・Java・Go・Rust・TypeScript・PHP・PowerShell）。</summary>
    Braces,

    /// <summary>字下げで表す（Python・F#）。</summary>
    Indent,

    /// <summary>End ～ / end で閉じる（Visual Basic・Ruby・PL/SQL）。</summary>
    EndKeyword,
}

/// <summary>このPCで「本物の生成」ができるかどうか。</summary>
public enum RealGenerationKind
{
    /// <summary>アプリに同梱した公式コンパイラーで生成する（追加の導入は不要）。</summary>
    BuiltIn,

    /// <summary>PC に入っている公式ツールを呼んで生成する。</summary>
    ExternalTool,

    /// <summary>公式ツールが無いので、図解と簡易解析だけで学ぶ。</summary>
    ConceptOnly,
}

/// <summary>字句（トークン）を読み分けるための書き方の約束。言語ごとに 1 つ。</summary>
public sealed record LexProfile
{
    public string[] LineComments { get; init; } = [];
    public (string Open, string Close)[] BlockComments { get; init; } = [];
    public char[] StringQuotes { get; init; } = ['"'];
    public bool BackslashEscapes { get; init; } = true;
    public bool DoubledQuoteEscapes { get; init; }
    public string[] TripleQuotes { get; init; } = [];
    public bool CaseInsensitiveKeywords { get; init; }
    public string IdentifierExtraStart { get; init; } = "_";
    public string IdentifierExtraPart { get; init; } = "_";

    /// <summary>識別子の頭に付く記号（PHP の $、PowerShell の $ など）。記号ごと 1 語として読む。</summary>
    public string SigilPrefixes { get; init; } = "";

    /// <summary>公式の定義に演算子が無い言語のための、記号の候補（長いものから照合する）。</summary>
    public string[] FallbackOperators { get; init; } = [];
}

/// <summary>ソースが実行できる形になるまでの 1 段。</summary>
public sealed record PipelineStage(
    string Key,
    string Name,
    string Input,
    string Output,
    string Detail,
    StageView View);

/// <summary>その段の「本物」を画面のどこで見られるか。</summary>
public enum StageView
{
    Source,
    Tokens,
    Tree,
    Semantic,
    Generated,
    Run,
}

/// <summary>言語 1 つ分の説明（構造・生成の仕組み・実行の仕組み）。</summary>
public sealed record LanguageInfo
{
    public required string Code { get; init; }
    public required string Name { get; init; }
    public required Vendor Vendor { get; init; }
    public required string Provider { get; init; }
    public required string Summary { get; init; }
    public required string Paradigm { get; init; }
    public required string Typing { get; init; }
    public required string GeneratedForm { get; init; }
    public required string Runtime { get; init; }
    public required string RuntimeGroup { get; init; }
    public required string FileExtension { get; init; }
    public required BlockStyle BlockStyle { get; init; }
    public required LexProfile Lex { get; init; }
    public required IReadOnlyList<PipelineStage> Pipeline { get; init; }
    public required RealGenerationKind RealKind { get; init; }
    public required string RealToolLabel { get; init; }
    public required string OfficialHome { get; init; }

    /// <summary>このPCに公式ツールが無いとき、本物の生成物を見るための公式のコマンド。</summary>
    public string ManualCommand { get; init; } = "";

    /// <summary>構造図に出す「意味解析で決まること」の要点。</summary>
    public IReadOnlyList<string> SemanticPoints { get; init; } = [];

    /// <summary>構造図に出す「実行のしかた」の要点。</summary>
    public IReadOnlyList<string> RuntimePoints { get; init; } = [];

    public int SortOrder { get; init; }

    public override string ToString() => Name;
}

public static class VendorText
{
    public static string Label(Vendor vendor) => vendor switch
    {
        Vendor.Microsoft => "Microsoft",
        Vendor.Oracle => "Oracle",
        Vendor.Oss => "OSS（オープンソース）",
        _ => vendor.ToString(),
    };

    public static Vendor Parse(string text) => text switch
    {
        "Microsoft" => Vendor.Microsoft,
        "Oracle" => Vendor.Oracle,
        _ => Vendor.Oss,
    };
}
