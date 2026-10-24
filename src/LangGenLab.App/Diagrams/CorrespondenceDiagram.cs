using LangGenLab.Core.Models;

namespace LangGenLab.App.Diagrams;

/// <summary>
/// 対応図: 左にソースの行、右に生成物（IL・バイトコード・JavaScript）の行を並べ、
/// 「この行から、これらの命令ができた」を曲線で結ぶ。
/// 対応はコンパイラーが出した本物の情報（PDB のシーケンスポイント・LineNumberTable・ソースマップ・dis の行番号）。
/// ソースの列は画面に固定し、右の生成物だけをスクロールする（Python のように関数ごとに命令が並ぶ言語でも見失わない）。
/// </summary>
internal sealed class CorrespondenceDiagram : DiagramControl
{
    private const float LineHeight = 17f;
    private const float HeaderTop = 30f;
    private static readonly Color[] Palette =
    [
        Color.FromArgb(0, 103, 184), Color.FromArgb(199, 70, 52), Color.FromArgb(46, 125, 50), Color.FromArgb(142, 68, 173),
        Color.FromArgb(211, 120, 0), Color.FromArgb(0, 137, 123), Color.FromArgb(173, 20, 87), Color.FromArgb(84, 110, 122),
    ];

    private readonly Dictionary<int, RectangleF> _sourceRects = [];
    private string[] _source = [];
    private GeneratedArtifact? _artifact;
    private int _selectedLine;

    public event EventHandler<int>? LineClicked;

    public void SetData(string source, GeneratedArtifact? artifact)
    {
        _source = source.Replace("\r\n", "\n", StringComparison.Ordinal).TrimEnd('\n').Split('\n');
        _artifact = artifact;
        AutoScrollPosition = Point.Empty;
        Invalidate();
    }

    /// <summary>行を選ぶ。その行から作られた最初の命令が見えるように、右の列をスクロールする。</summary>
    public void SelectLine(int line)
    {
        _selectedLine = line;
        if (_artifact is not null)
        {
            var index = _artifact.Lines.FindIndex(l => l.SourceLine == line);
            if (index >= 0)
            {
                var y = (int)(HeaderTop + (index * LineHeight));
                var viewTop = -AutoScrollPosition.Y;
                if (y < viewTop + HeaderTop || y > viewTop + ClientSize.Height - 40)
                {
                    AutoScrollPosition = new Point(-AutoScrollPosition.X, Math.Max(0, y - 80));
                }
            }
        }

        Invalidate();
    }

    protected override void OnScroll(ScrollEventArgs se)
    {
        base.OnScroll(se);
        Invalidate();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        Invalidate();
    }

    protected override void Draw(Graphics g)
    {
        _sourceRects.Clear();
        if (_artifact is null || !_artifact.HasMapping)
        {
            DrawText(g, _artifact is null
                ? "まだ生成物がありません。［生成する］を押してください。"
                : "この生成物には、ソースの行との対応の情報がありません（［生成物］で中身を見られます）。",
                UiTheme.BaseFont, UiTheme.Muted, new RectangleF(10, 10, Math.Max(400, ClientSize.Width - 20), 40));
            return;
        }

        var width = Math.Max(ClientSize.Width - 20, 700);
        var leftWidth = width * 0.36f;
        var gap = width * 0.14f;
        var rightX = 10 + leftWidth + gap;
        var rightWidth = width - leftWidth - gap;
        var viewTop = -AutoScrollPosition.Y;
        var viewBottom = viewTop + ClientSize.Height;
        var lines = _artifact.Lines;

        // ソースの列が画面に収まるなら、画面に固定する（右だけスクロール）
        var sticky = (HeaderTop + (_source.Length * LineHeight)) < ClientSize.Height;
        var sourceTop = sticky ? viewTop + HeaderTop : HeaderTop;

        var byLine = new Dictionary<int, List<int>>();
        for (var i = 0; i < lines.Count; i++)
        {
            if (lines[i].SourceLine is { } s && s >= 1 && s <= _source.Length)
            {
                if (!byLine.TryGetValue(s, out var list))
                {
                    list = [];
                    byLine[s] = list;
                }

                list.Add(i);
            }
        }

        var anySelected = _selectedLine > 0 && byLine.ContainsKey(_selectedLine);

        // 曲線（右の行が見えている範囲だけ）。見えない行の数は、ソースの行の右に ↑↓ で出す
        var hiddenAbove = new Dictionary<int, int>();
        var hiddenBelow = new Dictionary<int, int>();
        foreach (var (line, indexes) in byLine)
        {
            var color = Palette[(line - 1) % Palette.Length];
            var emphasized = !anySelected || line == _selectedLine;
            using var pen = new Pen(Color.FromArgb(emphasized ? 200 : 30, color), emphasized && anySelected ? 2f : 1.2f);
            var from = new PointF(10 + leftWidth, sourceTop + ((line - 1) * LineHeight) + (LineHeight / 2));
            foreach (var index in indexes)
            {
                var y = HeaderTop + (index * LineHeight);
                if (y + LineHeight < viewTop + HeaderTop)
                {
                    hiddenAbove[line] = hiddenAbove.GetValueOrDefault(line) + 1;
                    continue;
                }

                if (y > viewBottom)
                {
                    hiddenBelow[line] = hiddenBelow.GetValueOrDefault(line) + 1;
                    continue;
                }

                var to = new PointF(rightX - 4, y + (LineHeight / 2));
                g.DrawBezier(pen, from, new PointF(from.X + (gap / 2), from.Y), new PointF(to.X - (gap / 2), to.Y), to);
            }
        }

        // 生成物の行
        for (var i = 0; i < lines.Count; i++)
        {
            var y = HeaderTop + (i * LineHeight);
            if (y + LineHeight < viewTop || y > viewBottom)
            {
                continue;
            }

            var source = lines[i].SourceLine;
            var rect = new RectangleF(rightX, y, rightWidth, LineHeight);
            if (source is { } s && s == _selectedLine)
            {
                using var brush = new SolidBrush(UiTheme.Highlight);
                g.FillRectangle(brush, rect);
            }

            if (source is { } sl && sl >= 1)
            {
                using var mark = new SolidBrush(Palette[(sl - 1) % Palette.Length]);
                g.FillRectangle(mark, rect.X - 4, rect.Y + 2, 3, LineHeight - 4);
            }

            DrawText(g, lines[i].Text, UiTheme.CodeSmallFont, source is null ? UiTheme.Muted : Color.Black, new RectangleF(rect.X + 2, rect.Y + 1, rect.Width, rect.Height), wrap: false);
        }

        // ソースの行（固定の場合は、生成物の上に白地で重ねる）
        if (sticky)
        {
            using var back = new SolidBrush(UiTheme.Surface);
            g.FillRectangle(back, 0, viewTop, 14 + leftWidth, ClientSize.Height);
        }

        using (var headerBack = new SolidBrush(UiTheme.Surface))
        {
            g.FillRectangle(headerBack, 0, viewTop, width + 20, HeaderTop - 4);
        }

        DrawText(g, "ソース（書いたコード）", UiTheme.BoldFont, UiTheme.Accent, new RectangleF(10, viewTop + 6, leftWidth, 20), wrap: false);
        DrawText(g, _artifact.Title + "（生成物）", UiTheme.BoldFont, UiTheme.Accent, new RectangleF(rightX, viewTop + 6, rightWidth, 20), wrap: false);
        for (var line = 1; line <= _source.Length; line++)
        {
            var rect = new RectangleF(10, sourceTop + ((line - 1) * LineHeight), leftWidth, LineHeight);
            _sourceRects[line] = rect;
            var mapped = byLine.ContainsKey(line);
            if (line == _selectedLine)
            {
                using var brush = new SolidBrush(UiTheme.Highlight);
                g.FillRectangle(brush, rect);
            }

            var color = mapped ? Palette[(line - 1) % Palette.Length] : UiTheme.Muted;
            using (var mark = new SolidBrush(mapped ? color : Color.FromArgb(220, 220, 220)))
            {
                g.FillRectangle(mark, rect.X, rect.Y + 2, 4, LineHeight - 4);
            }

            var more = (hiddenAbove.TryGetValue(line, out var up) ? $" ↑{up}" : "") + (hiddenBelow.TryGetValue(line, out var down) ? $" ↓{down}" : "");
            DrawText(g, $"{line,3}  {_source[line - 1]}", UiTheme.CodeSmallFont, mapped ? Color.Black : UiTheme.Muted, new RectangleF(rect.X + 6, rect.Y + 1, rect.Width - 46, rect.Height), wrap: false);
            if (more.Length > 0)
            {
                DrawText(g, more, UiTheme.SmallFont, color, new RectangleF(rect.Right - 44, rect.Y + 1, 46, rect.Height), wrap: false);
            }
        }

        if (sticky)
        {
            DrawText(g, "行を押すと、その行から作られた命令へ右側が移動します。↑↓ は画面の外にある命令の数。",
                UiTheme.SmallFont, UiTheme.Muted, new RectangleF(10, sourceTop + (_source.Length * LineHeight) + 10, leftWidth, 40));
        }

        var height = Math.Max(HeaderTop + (lines.Count * LineHeight), sticky ? 0 : HeaderTop + (_source.Length * LineHeight)) + 20;
        AutoScrollMinSize = new Size((int)width + 20, (int)height);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var p = ToDiagram(e.Location);
        var hit = _sourceRects.FirstOrDefault(kv => kv.Value.Contains(p));
        if (hit.Key > 0)
        {
            LineClicked?.Invoke(this, hit.Key);
        }
    }
}
