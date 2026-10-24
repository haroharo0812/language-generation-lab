using LangGenLab.Core.Models;

namespace LangGenLab.Core.Catalog;

/// <summary>
/// レッスンの一覧。どの言語も同じ 6 つの題目（最小のプログラム・変数と型・分岐と繰り返し・関数・型の定義・その言語ならでは）で並べ、
/// 言語比較で横に並べられるようにする。
/// 本物を生成できる言語のレッスンは、テストで実際にコンパイル・実行して確かめている。
/// </summary>
public static partial class LessonCatalog
{
    /// <summary>レッスンの内容を変えたら上げる（DB のレッスンを入れ替える合図）。</summary>
    public const string Version = "2026-10-24.3";

    public static IReadOnlyList<Lesson> All { get; } = Build();

    private static List<Lesson> Build()
    {
        var list = new List<Lesson>();
        list.AddRange(CSharp());
        list.AddRange(VisualBasic());
        list.AddRange(FSharp());
        list.AddRange(TypeScript());
        list.AddRange(PowerShell());
        list.AddRange(Java());
        list.AddRange(PlSql());
        list.AddRange(Python());
        list.AddRange(Rust());
        list.AddRange(Go());
        list.AddRange(Ruby());
        list.AddRange(Php());
        return list;
    }

    /// <summary>行の解説。行番号ではなく「その行に含まれる文字」で指す（コードを直しても行がずれない）。</summary>
    private sealed record Anchor(string Text, string Note);

    private static Anchor N(string text, string note) => new(text, note);

    private static Lesson L(
        string lang,
        string topic,
        string title,
        string code,
        string[] points,
        Anchor[] notes,
        string watch,
        string spec,
        string conceptual = "")
    {
        var normalized = code.Replace("\r\n", "\n", StringComparison.Ordinal).Trim('\n') + "\n";
        var lines = normalized.Split('\n');
        var resolved = new List<LineNote>();
        var from = 0;
        foreach (var anchor in notes)
        {
            var index = -1;
            for (var i = from; i < lines.Length; i++)
            {
                if (lines[i].Contains(anchor.Text, StringComparison.Ordinal))
                {
                    index = i;
                    break;
                }
            }

            if (index < 0)
            {
                // 前の解説より上の行を指すこともある（順不同の指定を許す）
                index = Array.FindIndex(lines, l => l.Contains(anchor.Text, StringComparison.Ordinal));
            }

            if (index < 0)
            {
                throw new InvalidOperationException($"レッスン {lang}/{topic} の解説の目印が見つかりません: {anchor.Text}");
            }

            resolved.Add(new LineNote(index + 1, anchor.Note));
            from = index + 1;
        }

        var seq = Array.IndexOf(LessonTopic.All, topic) + 1;
        return new Lesson
        {
            Id = $"{lang}-{seq:00}-{topic}",
            LangCode = lang,
            Topic = topic,
            Seq = seq,
            Title = title,
            Code = normalized,
            Points = points,
            LineNotes = resolved.OrderBy(n => n.Line).ToList(),
            WatchPoint = watch,
            ConceptualOutput = conceptual,
            SpecUrl = spec,
        };
    }
}
