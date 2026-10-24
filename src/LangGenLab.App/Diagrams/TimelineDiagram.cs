using LangGenLab.Core.Models;

namespace LangGenLab.App.Diagrams;

/// <summary>
/// 版の年表: 公式から取り込んだ版を、公開日（無ければ版の順）で横に並べる。
/// 点を押すと、その版で入った機能を下の一覧に出す。
/// </summary>
internal sealed class TimelineDiagram : DiagramControl
{
    private readonly List<(RectangleF Hit, VersionInfo Version)> _points = [];
    private List<VersionInfo> _versions = [];
    private Color _color = UiTheme.Accent;
    private string? _selected;
    private bool _byDate;

    public event EventHandler<VersionInfo>? VersionClicked;

    public void SetVersions(IEnumerable<VersionInfo> versions, Color color)
    {
        _versions = versions.ToList();
        _color = color;
        _byDate = _versions.Count > 0 && _versions.Count(v => v.ReleasedOn is not null) >= _versions.Count * 0.6;
        _versions = _byDate
            ? _versions.Where(v => v.ReleasedOn is not null).OrderBy(v => v.ReleasedOn).ThenBy(v => v, Comparer<VersionInfo>.Create(VersionOrder.Compare)).ToList()
            : _versions.OrderBy(v => v, Comparer<VersionInfo>.Create(VersionOrder.Compare)).ToList();
        _selected = null;
        Invalidate();
    }

    public void Select(string? version)
    {
        _selected = version;
        Invalidate();
    }

    protected override void Draw(Graphics g)
    {
        _points.Clear();
        if (_versions.Count == 0)
        {
            DrawText(g, "版の定義がありません。［定義の更新］で公式から取り込んでください。", UiTheme.BaseFont, UiTheme.Muted, new RectangleF(10, 10, 600, 30));
            return;
        }

        var width = Math.Max(ClientSize.Width - 20f, _versions.Count * (_byDate ? 14f : 46f));
        var axisY = Math.Max(195f, ClientSize.Height / 2f);
        const float left = 30f;
        var usable = width - 60f;
        using var axisPen = new Pen(Color.FromArgb(150, 158, 170), 2f);
        g.DrawLine(axisPen, left, axisY, left + usable, axisY);

        DateTime first = default;
        double span = 1;
        if (_byDate)
        {
            first = _versions[0].ReleasedOn!.Value;
            span = Math.Max(1, (_versions[^1].ReleasedOn!.Value - first).TotalDays);

            // 年の目盛り
            for (var year = first.Year; year <= _versions[^1].ReleasedOn!.Value.Year + 1; year++)
            {
                var x = left + (float)((new DateTime(year, 1, 1) - first).TotalDays / span * usable);
                if (x < left || x > left + usable)
                {
                    continue;
                }

                using var tick = new Pen(Color.FromArgb(215, 220, 228));
                g.DrawLine(tick, x, axisY - 6, x, axisY + 6);
                DrawText(g, year.ToString(System.Globalization.CultureInfo.InvariantCulture), UiTheme.SmallFont, UiTheme.Muted, new RectangleF(x - 16, axisY + 8, 40, 16), wrap: false);
            }
        }

        // 名前の札は、重ならないように上下の段に振り分ける
        var laneRight = new float[8];
        Array.Fill(laneRight, float.MinValue);
        for (var i = 0; i < _versions.Count; i++)
        {
            var v = _versions[i];
            var x = _byDate
                ? left + (float)((v.ReleasedOn!.Value - first).TotalDays / span * usable)
                : left + (_versions.Count == 1 ? usable / 2 : i * usable / (_versions.Count - 1));
            var major = VersionOrder.IsMajor(v.Version) || !_byDate;
            var color = ChannelColor(v.Channel);
            var radius = major ? 6f : 3f;
            using (var brush = new SolidBrush(color))
            {
                g.FillEllipse(brush, x - radius, axisY - radius, radius * 2, radius * 2);
            }

            if (v.Version == _selected)
            {
                using var ring = new Pen(UiTheme.Caution, 2.5f);
                g.DrawEllipse(ring, x - radius - 4, axisY - radius - 4, (radius + 4) * 2, (radius + 4) * 2);
            }

            _points.Add((new RectangleF(x - 8, axisY - 8, 16, 16), v));
            if (!major && v.Version != _selected)
            {
                continue;
            }

            var label = v.Version + (v.ReleasedOn is { } d ? "\n" + d.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) : "");
            var size = g.MeasureString(label, UiTheme.SmallFont);
            var lane = Array.FindIndex(laneRight, r => r < x - (size.Width / 2) - 4);
            if (lane < 0)
            {
                continue;
            }

            laneRight[lane] = x + (size.Width / 2);
            var above = lane % 2 == 0;
            var level = (lane / 2) + 1;
            var labelY = above ? axisY - 14 - (level * 34) : axisY + 22 + ((level - 1) * 34) + (_byDate ? 14 : 0);
            using (var stem = new Pen(Color.FromArgb(120, color)))
            {
                g.DrawLine(stem, x, axisY, x, above ? labelY + size.Height : labelY);
            }

            var rect = new RectangleF(x - (size.Width / 2) - 3, labelY, size.Width + 6, size.Height);
            FillRounded(g, rect, 4, v.Version == _selected ? UiTheme.Highlight : Color.White, color);
            DrawCenteredText(g, label, UiTheme.SmallFont, Color.Black, rect);
            _points.Add((rect, v));
        }

        DrawLegend(g);
        AutoScrollMinSize = new Size((int)width + 20, (int)(axisY + 200));
    }

    private static Color ChannelColor(string channel) => channel switch
    {
        "LTS" => Color.FromArgb(27, 94, 32),
        "プレビュー" or "プレリリース" or "開発中" => Color.FromArgb(230, 126, 34),
        "サポート終了" => Color.FromArgb(150, 150, 150),
        "修正版" or "セキュリティ修正" or "セキュリティ修正のみ" => Color.FromArgb(120, 144, 156),
        _ => Color.FromArgb(0, 103, 184),
    };

    private static void DrawLegend(Graphics g)
    {
        var items = new[] { ("安定版・正式版", "安定版"), ("LTS（長期サポート）", "LTS"), ("プレビュー・開発中", "プレビュー"), ("修正版", "修正版"), ("サポート終了", "サポート終了") };
        var x = 10f;
        foreach (var (label, channel) in items)
        {
            using var brush = new SolidBrush(ChannelColor(channel));
            g.FillEllipse(brush, x, 10, 10, 10);
            var size = g.MeasureString(label, UiTheme.SmallFont);
            DrawText(g, label, UiTheme.SmallFont, UiTheme.Muted, new RectangleF(x + 14, 7, size.Width + 4, 16), wrap: false);
            x += size.Width + 30;
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var p = ToDiagram(e.Location);
        var hit = _points.FirstOrDefault(pt => pt.Hit.Contains(p)).Version;
        if (hit is not null)
        {
            _selected = hit.Version;
            Invalidate();
            VersionClicked?.Invoke(this, hit);
        }
    }
}
