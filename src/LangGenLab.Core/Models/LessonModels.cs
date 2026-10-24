namespace LangGenLab.Core.Models;

/// <summary>どの言語でも同じ順で学べるように、レッスンの題目をそろえる。言語比較もこの単位で行う。</summary>
public static class LessonTopic
{
    public const string Hello = "hello";
    public const string Variables = "vars";
    public const string Control = "control";
    public const string Functions = "func";
    public const string Types = "types";
    public const string Special = "special";

    public static readonly string[] All = [Hello, Variables, Control, Functions, Types, Special];

    public static string Label(string topic) => topic switch
    {
        Hello => "① 最小のプログラム",
        Variables => "② 変数と型",
        Control => "③ 分岐と繰り返し",
        Functions => "④ 関数と呼び出し",
        Types => "⑤ 型を定義する",
        Special => "⑥ この言語ならでは",
        _ => topic,
    };
}

/// <summary>コードの 1 行に付ける解説。</summary>
public sealed record LineNote(int Line, string Note);

/// <summary>レッスン 1 つ。書き方（コード）と、生成されるものの見どころを対にする。</summary>
public sealed record Lesson
{
    public required string Id { get; init; }
    public required string LangCode { get; init; }
    public required string Topic { get; init; }
    public required string Title { get; init; }
    public required string Code { get; init; }

    /// <summary>書き方のポイント（仕様の決まりごと）。</summary>
    public IReadOnlyList<string> Points { get; init; } = [];

    public IReadOnlyList<LineNote> LineNotes { get; init; } = [];

    /// <summary>生成物のどこを見ればよいか。</summary>
    public string WatchPoint { get; init; } = "";

    /// <summary>本物を生成できない言語での、生成物の説明（図解）。</summary>
    public string ConceptualOutput { get; init; } = "";

    /// <summary>このレッスンの根拠にした公式ページ。</summary>
    public string SpecUrl { get; init; } = "";

    public int Seq { get; init; }

    public override string ToString() => $"{LessonTopic.Label(Topic)}  {Title}";
}
