using System.Drawing.Drawing2D;
using LangGenLab.Core.Models;

namespace LangGenLab.App.Diagrams;

/// <summary>
/// 全体図: 提供元（Microsoft・Oracle・OSS）ごとの言語と、それぞれが最後に何の上で動くか（実行環境）を線で結ぶ。
/// 「C# と VB と F# と PowerShell は同じ CLR で動く」「TypeScript は JavaScript になってから動く」などを一目で見せる。
/// </summary>
internal sealed class FamilyMapDiagram : DiagramControl
{
    private static readonly string[] RuntimeOrder =
        ["CLR（.NET）", "JavaScript エンジン", "JVM", "Oracle Database", "CPython VM", "ネイティブ（機械語）", "YARV（Ruby VM）", "Zend VM"];

    private readonly Dictionary<string, RectangleF> _languageBoxes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, RectangleF> _runtimeBoxes = new(StringComparer.Ordinal);
    private IReadOnlyList<LanguageInfo> _languages = [];
    private Func<LanguageInfo, string> _subtitle = _ => "";
    private Func<LanguageInfo, bool> _isReal = _ => false;
    private string? _hover;
    private string? _selected;

    public event EventHandler<LanguageInfo>? LanguageClicked;

    public void SetData(IReadOnlyList<LanguageInfo> languages, Func<LanguageInfo, string> subtitle, Func<LanguageInfo, bool> isReal, string? selected)
    {
        _languages = languages;
        _subtitle = subtitle;
        _isReal = isReal;
        _selected = selected;
        Invalidate();
    }

    public void Select(string? code)
    {
        _selected = code;
        Invalidate();
    }

    protected override void Draw(Graphics g)
    {
        var width = Math.Max(ClientSize.Width, 900);
        var height = Math.Max(ClientSize.Height, 600);
        AutoScrollMinSize = new Size(900, 600);
        _languageBoxes.Clear();
        _runtimeBoxes.Clear();

        // 1. 位置を先に決める（線を箱の「下」に描くため、描く順は 列 → 線 → 箱）
        var vendors = new[] { Vendor.Microsoft, Vendor.Oracle, Vendor.Oss };
        var columnWidth = (width - 40f) / vendors.Length;
        const float top = 16f;
        const float headerHeight = 34f;
        const float boxHeight = 58f;
        const float gap = 10f;
        var columns = new List<(Vendor Vendor, RectangleF Column)>();
        for (var c = 0; c < vendors.Length; c++)
        {
            var x = 20f + (c * columnWidth);
            var column = new RectangleF(x + 6, top, columnWidth - 12, height * 0.58f);
            columns.Add((vendors[c], column));
            var y = column.Y + headerHeight + gap;
            foreach (var lang in _languages.Where(l => l.Vendor == vendors[c]))
            {
                _languageBoxes[lang.Code] = new RectangleF(column.X + 12, y, column.Width - 24, boxHeight);
                y += boxHeight + gap;
            }
        }

        var runtimeTop = top + (height * 0.58f) + 70;
        var used = RuntimeOrder.Where(r => _languages.Any(l => l.RuntimeGroup == r)).ToList();
        var runtimeWidth = (width - 40f) / Math.Max(1, used.Count);
        for (var i = 0; i < used.Count; i++)
        {
            _runtimeBoxes[used[i]] = new RectangleF(20 + (i * runtimeWidth) + 4, runtimeTop, runtimeWidth - 8, 50);
        }

        // 2. 提供元の列
        foreach (var (vendor, column) in columns)
        {
            FillRounded(g, column, 10, UiTheme.VendorLight(vendor), UiTheme.VendorLight(vendor));
            var header = new RectangleF(column.X, column.Y, column.Width, headerHeight);
            FillRounded(g, header, 10, UiTheme.VendorColor(vendor), UiTheme.VendorColor(vendor));
            DrawCenteredText(g, VendorText.Label(vendor) + " が提供", UiTheme.SubHeadingFont, Color.White, header);
        }

        // 3. 言語 → 実行環境 の線（選んだ言語の線を太く、最後に描いて上に出す）
        foreach (var lang in _languages.OrderBy(l => l.Code == _selected || l.Code == _hover))
        {
            if (!_languageBoxes.TryGetValue(lang.Code, out var from) || !_runtimeBoxes.TryGetValue(lang.RuntimeGroup, out var to))
            {
                continue;
            }

            var emphasized = lang.Code == _selected || lang.Code == _hover;
            var start = new PointF(from.X + (from.Width / 2), from.Bottom);
            var end = new PointF(to.X + (to.Width / 2), to.Y);
            using var pen = new Pen(Color.FromArgb(emphasized ? 230 : 90, UiTheme.VendorColor(lang.Vendor)), emphasized ? 3f : 1.4f)
            {
                CustomEndCap = new AdjustableArrowCap(4, 5),
            };
            g.DrawBezier(pen, start, new PointF(start.X, start.Y + 80), new PointF(end.X, end.Y - 80), end);
        }

        // 4. 言語の箱（線の上に重ねる）
        foreach (var lang in _languages)
        {
            var box = _languageBoxes[lang.Code];
            var vendor = lang.Vendor;
            var selected = lang.Code == _selected;
            var hover = lang.Code == _hover;
            FillRounded(g, box, 8, selected ? Color.FromArgb(255, 248, 214) : Color.White,
                selected || hover ? UiTheme.VendorColor(vendor) : UiTheme.Border, selected ? 2.5f : hover ? 2f : 1f);
            DrawText(g, lang.Name, UiTheme.SubHeadingFont, UiTheme.VendorColor(vendor), new RectangleF(box.X + 10, box.Y + 6, box.Width - 90, 22), wrap: false);

            // 右上: このPCで本物を生成できるか
            var real = _isReal(lang);
            var badge = new RectangleF(box.Right - 78, box.Y + 7, 70, 18);
            FillRounded(g, badge, 9, real ? Color.FromArgb(220, 242, 228) : Color.FromArgb(240, 240, 240), real ? UiTheme.Ok : UiTheme.Border);
            DrawCenteredText(g, real ? "本物で生成" : "図解で学ぶ", UiTheme.SmallFont, real ? UiTheme.Ok : UiTheme.Muted, badge);
            DrawText(g, _subtitle(lang), UiTheme.SmallFont, UiTheme.Muted, new RectangleF(box.X + 10, box.Y + 30, box.Width - 16, 26));
        }

        // 5. 実行環境の箱
        DrawText(g, "↓ 最後に何の上で動くか（実行環境）", UiTheme.BoldFont, UiTheme.Muted, new RectangleF(20, runtimeTop - 30, 400, 20), wrap: false);
        foreach (var (name, box) in _runtimeBoxes)
        {
            FillRounded(g, box, 8, Color.FromArgb(52, 64, 84), Color.FromArgb(52, 64, 84));
            DrawCenteredText(g, name, UiTheme.BoldFont, Color.White, box);
        }

        DrawText(g, "箱を押すと、その言語を選びます。線は「その言語のプログラムが最後に動く場所」です（TypeScript は JavaScript に変換されてから動きます）。",
            UiTheme.BaseFont, UiTheme.Muted, new RectangleF(20, runtimeTop + 62, width - 40, 40));
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var p = ToDiagram(e.Location);
        var hit = _languageBoxes.FirstOrDefault(kv => kv.Value.Contains(p)).Key;
        if (hit != _hover)
        {
            _hover = hit;
            Cursor = hit is null ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var p = ToDiagram(e.Location);
        var hit = _languageBoxes.FirstOrDefault(kv => kv.Value.Contains(p)).Key;
        var lang = _languages.FirstOrDefault(l => l.Code == hit);
        if (lang is not null)
        {
            LanguageClicked?.Invoke(this, lang);
        }
    }
}
