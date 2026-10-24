using LangGenLab.Core.Models;

namespace LangGenLab.App.Diagrams;

/// <summary>
/// 言語の構造の図: 「字句 → 構文 → 意味 → 生成 → 実行」の 5 つの層を上から積み、
/// それぞれの層でこの言語が何を決めているかを書く。字句の層の件数は DB の定義（公式から取り込んだもの）から数える。
/// </summary>
internal sealed class StructureDiagram : DiagramControl
{
    private readonly List<(RectangleF Rect, string Layer)> _layers = [];
    private LanguageInfo? _language;
    private Func<string, int> _count = _ => 0;

    public event EventHandler<string>? LayerClicked;

    public void SetLanguage(LanguageInfo language, Func<string, int> countOfCategory)
    {
        _language = language;
        _count = countOfCategory;
        Invalidate();
    }

    protected override void Draw(Graphics g)
    {
        _layers.Clear();
        if (_language is null)
        {
            return;
        }

        var lang = _language;
        var color = UiTheme.VendorColor(lang.Vendor);
        var width = Math.Max(ClientSize.Width - 24f, 640f);
        var lex = lang.Lex;
        var comments = string.Join("・", lex.LineComments.Select(c => c.Trim() + " …（行末まで）").Concat(lex.BlockComments.Select(b => b.Open + " … " + b.Close)));
        var block = lang.BlockStyle switch
        {
            BlockStyle.Braces => "{ } で囲む",
            BlockStyle.Indent => "字下げ（インデント）で表す",
            _ => "End ～ / end で閉じる",
        };

        var layers = new (string Key, string Title, string Body)[]
        {
            ("lex", "① 字句（トークン）",
                $"予約語 {_count(SpecCategory.Reserved)} 語・文脈キーワード {_count(SpecCategory.Contextual)} 語・将来の予約 {_count(SpecCategory.Future)} 語・演算子 {_count(SpecCategory.Operator)} 件（公式から取り込んだ定義）\n" +
                $"コメント: {comments}　大文字小文字: {(lex.CaseInsensitiveKeywords ? "区別しない" : "区別する")}"),
            ("syntax", "② 構文（文・式・宣言の木）", $"ブロックは {block}。{lang.Paradigm}。"),
            ("semantic", "③ 意味（名前と型）", lang.Typing + "\n" + string.Join("・", lang.SemanticPoints)),
            ("generate", "④ 生成（コンパイラーが作るもの）", lang.GeneratedForm),
            ("run", "⑤ 実行（どこで、どう動くか）", lang.Runtime + "\n" + string.Join("・", lang.RuntimePoints)),
        };

        var y = 10f;
        const float height = 70f;
        const float labelWidth = 190f;
        for (var i = 0; i < layers.Length; i++)
        {
            var (key, title, body) = layers[i];
            var rect = new RectangleF(12, y, width, height);
            _layers.Add((rect, key));
            FillRounded(g, rect, 8, i % 2 == 0 ? Color.White : UiTheme.Canvas, UiTheme.Border);
            var label = new RectangleF(rect.X, rect.Y, labelWidth, rect.Height);
            FillRounded(g, label, 8, Color.FromArgb(40 + (i * 30), color), Color.FromArgb(40 + (i * 30), color));
            DrawCenteredText(g, title, UiTheme.SubHeadingFont, i >= 2 ? Color.White : Color.Black, label);
            DrawText(g, body, UiTheme.BaseFont, Color.FromArgb(30, 30, 30), new RectangleF(rect.X + labelWidth + 12, rect.Y + 8, rect.Width - labelWidth - 20, rect.Height - 10));
            if (i < layers.Length - 1)
            {
                Arrow(g, color, new PointF(rect.X + (labelWidth / 2), rect.Bottom), new PointF(rect.X + (labelWidth / 2), rect.Bottom + 12));
            }

            y += height + 12;
        }

        AutoScrollMinSize = new Size((int)width + 24, (int)y + 10);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var p = ToDiagram(e.Location);
        var hit = _layers.FirstOrDefault(l => l.Rect.Contains(p)).Layer;
        if (hit is not null)
        {
            LayerClicked?.Invoke(this, hit);
        }
    }
}
