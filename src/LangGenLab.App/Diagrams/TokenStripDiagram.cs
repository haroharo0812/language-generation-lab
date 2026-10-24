using LangGenLab.Core.Models;

namespace LangGenLab.App.Diagrams;

/// <summary>
/// 字句の図: ソースが「どんなトークンに切り分けられたか」を、行ごとに色つきの札（チップ）で並べる。
/// 札に指を置くと、そのトークンの種類と、DB の定義（公式の説明）を出す。
/// </summary>
internal sealed class TokenStripDiagram : DiagramControl
{
    private readonly List<(RectangleF Rect, Token Token)> _chips = [];
    private readonly ToolTip _tip = new() { InitialDelay = 200, AutoPopDelay = 15000 };
    private List<Token> _tokens = [];
    private Func<Token, string> _describe = _ => "";
    private int _selectedLine;
    private Token? _hover;

    public event EventHandler<int>? LineClicked;

    public void SetTokens(List<Token> tokens, Func<Token, string> describe)
    {
        _tokens = tokens;
        _describe = describe;
        _hover = null;
        AutoScrollPosition = Point.Empty;
        Invalidate();
    }

    public void SelectLine(int line)
    {
        _selectedLine = line;
        Invalidate();
    }

    protected override void Draw(Graphics g)
    {
        _chips.Clear();
        const float lineHeight = 26f;
        const float left = 46f;
        var y = 34f;
        DrawLegend(g);

        var maxRight = 400f;
        var line = _tokens.Count == 0 ? 1 : _tokens[0].Line;
        var x = left;
        DrawLineNumber(g, line, y, lineHeight);
        foreach (var token in _tokens)
        {
            if (token.Kind == TokenKind.NewLine)
            {
                y += lineHeight;
                x = left;
                line = token.Line + 1;
                DrawLineNumber(g, line, y, lineHeight);
                continue;
            }

            if (token.Line != line && token.Line > line)
            {
                y += lineHeight * (token.Line - line);
                x = left;
                line = token.Line;
                DrawLineNumber(g, line, y, lineHeight);
            }

            if (token.Kind == TokenKind.Whitespace)
            {
                x += Math.Min(24, 4 + (token.Text.Replace("\t", "    ", StringComparison.Ordinal).Length * 2));
                continue;
            }

            var text = token.Text.Length > 40 ? token.Text[..40] + "…" : token.Text.Replace("\n", "↵", StringComparison.Ordinal).Replace("\r", "", StringComparison.Ordinal);
            var size = g.MeasureString(text, UiTheme.CodeSmallFont);
            var rect = new RectangleF(x, y + 3, size.Width + 8, lineHeight - 6);
            var selected = token.Line == _selectedLine;
            FillRounded(g, rect, 4, UiTheme.TokenBack(token.Kind), selected ? UiTheme.Caution : token == _hover ? UiTheme.Accent : Color.FromArgb(205, 210, 218), selected ? 1.6f : 1f);
            DrawText(g, text, UiTheme.CodeSmallFont, UiTheme.TokenColor(token.Kind), new RectangleF(rect.X + 4, rect.Y + 2, rect.Width, rect.Height), wrap: false);
            _chips.Add((rect, token));
            x = rect.Right + 4;
            maxRight = Math.Max(maxRight, x);
        }

        AutoScrollMinSize = new Size((int)maxRight + 20, (int)(y + lineHeight + 10));
    }

    private static void DrawLineNumber(Graphics g, int line, float y, float height) =>
        DrawText(g, line.ToString(System.Globalization.CultureInfo.InvariantCulture), UiTheme.CodeSmallFont, UiTheme.Muted, new RectangleF(4, y + 5, 36, height), wrap: false);

    private static void DrawLegend(Graphics g)
    {
        var kinds = new[] { TokenKind.Reserved, TokenKind.Contextual, TokenKind.Future, TokenKind.Identifier, TokenKind.Operator, TokenKind.Number, TokenKind.String, TokenKind.Comment };
        var x = 6f;
        foreach (var kind in kinds)
        {
            var label = UiTheme.TokenLabel(kind);
            var size = g.MeasureString(label, UiTheme.SmallFont);
            var rect = new RectangleF(x, 6, size.Width + 10, 18);
            FillRounded(g, rect, 4, UiTheme.TokenBack(kind), Color.FromArgb(205, 210, 218));
            DrawCenteredText(g, label, UiTheme.SmallFont, UiTheme.TokenColor(kind), rect);
            x = rect.Right + 6;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = ToDiagram(e.Location);
        var hit = _chips.FirstOrDefault(c => c.Rect.Contains(p)).Token;
        if (hit != _hover)
        {
            _hover = hit;
            Invalidate();
            if (hit is null)
            {
                _tip.Hide(this);
            }
            else
            {
                _tip.Show(_describe(hit), this, e.Location.X + 12, e.Location.Y + 18, 15000);
            }
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var p = ToDiagram(e.Location);
        var hit = _chips.FirstOrDefault(c => c.Rect.Contains(p)).Token;
        if (hit is not null)
        {
            LineClicked?.Invoke(this, hit.Line);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _tip.Dispose();
        }

        base.Dispose(disposing);
    }
}
