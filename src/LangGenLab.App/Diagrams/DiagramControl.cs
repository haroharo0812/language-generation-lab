using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace LangGenLab.App.Diagrams;

/// <summary>
/// 図を描く部品の共通の土台。ちらつかないよう二重バッファーで描き、図が大きければスクロールできる。
/// 描くのは表示が変わったときだけ（低スペックの PC で、常に描き直さない）。
/// </summary>
internal abstract class DiagramControl : ScrollableControl
{
    protected DiagramControl()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = UiTheme.Surface;
        AutoScroll = true;
        Font = UiTheme.BaseFont;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
        Draw(g);
    }

    protected abstract void Draw(Graphics g);

    /// <summary>画面上の点を、図の座標（スクロールぶんを戻した位置）にする。</summary>
    protected Point ToDiagram(Point client) => new(client.X - AutoScrollPosition.X, client.Y - AutoScrollPosition.Y);

    protected static void DrawCenteredText(Graphics g, string text, Font font, Color color, RectangleF rect)
    {
        using var brush = new SolidBrush(color);
        using var format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter };
        g.DrawString(text, font, brush, rect, format);
    }

    protected static void DrawText(Graphics g, string text, Font font, Color color, RectangleF rect, bool wrap = true)
    {
        using var brush = new SolidBrush(color);
        using var format = new StringFormat { Trimming = StringTrimming.EllipsisCharacter };
        if (!wrap)
        {
            format.FormatFlags |= StringFormatFlags.NoWrap;
        }

        g.DrawString(text, font, brush, rect, format);
    }

    protected static void FillRounded(Graphics g, RectangleF rect, float radius, Color fill, Color border, float borderWidth = 1f)
    {
        using var path = UiTheme.RoundedRect(rect, radius);
        using var brush = new SolidBrush(fill);
        using var pen = new Pen(border, borderWidth);
        g.FillPath(brush, path);
        g.DrawPath(pen, path);
    }

    protected static void Arrow(Graphics g, Color color, PointF from, PointF to, float width = 2f)
    {
        using var pen = new Pen(color, width) { CustomEndCap = new AdjustableArrowCap(4, 5) };
        g.DrawLine(pen, from, to);
    }
}
