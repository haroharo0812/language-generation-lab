using System.Globalization;
using LangGenLab.Core.Models;

namespace LangGenLab.App.Controls;

/// <summary>
/// 生成物（IL・バイトコード・JavaScript など）を 1 行ずつ並べる一覧。左端にその行を作ったソースの行番号を出し、
/// コードで選んだ行から作られた行を光らせる。行を押すと、元のソースの行へ戻れる。
/// 自分で描く（OwnerDraw）ので、数千行でも軽い。
/// </summary>
internal sealed class GeneratedList : ListBox
{
    private readonly Font _bold = new(UiTheme.CodeSmallFont, FontStyle.Bold);
    private int _selectedSource;

    public GeneratedList()
    {
        DrawMode = DrawMode.OwnerDrawFixed;
        Font = UiTheme.CodeSmallFont;
        ItemHeight = 18;
        IntegralHeight = false;
        HorizontalScrollbar = true;
        BorderStyle = BorderStyle.FixedSingle;
        SelectionMode = SelectionMode.One;
    }

    public event EventHandler<int>? SourceLineClicked;

    public void SetArtifact(GeneratedArtifact? artifact)
    {
        BeginUpdate();
        Items.Clear();
        var widest = 200;
        if (artifact is not null)
        {
            foreach (var line in artifact.Lines)
            {
                Items.Add(line);
                widest = Math.Max(widest, TextRenderer.MeasureText(line.Text, Font).Width + 70);
            }
        }

        HorizontalExtent = widest;
        EndUpdate();
    }

    public void HighlightSource(int line)
    {
        _selectedSource = line;
        Invalidate();
        for (var i = 0; i < Items.Count; i++)
        {
            if (Items[i] is GenLine { SourceLine: { } s } && s == line)
            {
                if (i < TopIndex || i > TopIndex + (ClientSize.Height / ItemHeight) - 2)
                {
                    TopIndex = Math.Max(0, i - 3);
                }

                break;
            }
        }
    }

    protected override void OnDrawItem(DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= Items.Count || Items[e.Index] is not GenLine line)
        {
            return;
        }

        var g = e.Graphics;
        var highlighted = line.SourceLine is { } s && s == _selectedSource;
        var header = line.SourceLine is null && line.Text.Length > 0 && !line.Text.StartsWith(' ');
        var back = (e.State & DrawItemState.Selected) != 0 ? Color.FromArgb(205, 223, 245) : highlighted ? UiTheme.Highlight : header ? UiTheme.AccentLight : Color.White;
        using (var brush = new SolidBrush(back))
        {
            g.FillRectangle(brush, e.Bounds);
        }

        var badge = line.SourceLine is { } n ? n.ToString(CultureInfo.InvariantCulture) : "";
        var badgeRect = new Rectangle(e.Bounds.X + 2, e.Bounds.Y + 1, 34, e.Bounds.Height - 2);
        if (badge.Length > 0)
        {
            using var badgeBrush = new SolidBrush(highlighted ? UiTheme.Caution : Color.FromArgb(225, 230, 238));
            g.FillRectangle(badgeBrush, badgeRect);
            TextRenderer.DrawText(g, badge, UiTheme.SmallFont, badgeRect, highlighted ? Color.White : UiTheme.Muted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        var textRect = new Rectangle(e.Bounds.X + 42, e.Bounds.Y, e.Bounds.Width - 42, e.Bounds.Height);
        TextRenderer.DrawText(g, line.Text, header ? _bold : Font, textRect, header ? UiTheme.Accent : line.SourceLine is null ? UiTheme.Muted : Color.Black,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _bold.Dispose();
        }

        base.Dispose(disposing);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (SelectedItem is GenLine { SourceLine: { } line })
        {
            SourceLineClicked?.Invoke(this, line);
        }
    }

    protected override void OnSelectedIndexChanged(EventArgs e)
    {
        base.OnSelectedIndexChanged(e);
        if (SelectedItem is GenLine { SourceLine: { } line })
        {
            SourceLineClicked?.Invoke(this, line);
        }
    }
}
