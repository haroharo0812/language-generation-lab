using LangGenLab.Core.Models;

namespace LangGenLab.App.Diagrams;

/// <summary>
/// 生成の過程の図: ソース → 字句解析 → 構文解析 → … → 実行 の段を矢印でつなぐ。
/// 段を押すと、その段で作られたもの（トークン・構文木・IL など）を見る場所へ切り替える。
/// 各段の右上の印は、このPCで「本物」を見られるか（本物・定義で再現・図解）。
/// </summary>
internal sealed class PipelineDiagram : DiagramControl
{
    private readonly List<RectangleF> _boxes = [];
    private IReadOnlyList<PipelineStage> _stages = [];
    private Func<PipelineStage, string> _badge = _ => "";
    private Color _color = UiTheme.Accent;
    private int _selected = -1;
    private int _hover = -1;

    public PipelineDiagram()
    {
        AutoScroll = false;
        Height = 118;
    }

    public event EventHandler<PipelineStage>? StageClicked;

    public void SetStages(IReadOnlyList<PipelineStage> stages, Color color, Func<PipelineStage, string> badge)
    {
        _stages = stages;
        _color = color;
        _badge = badge;
        _selected = -1;
        Invalidate();
    }

    public void SelectStage(StageView view)
    {
        var index = _stages.ToList().FindIndex(s => s.View == view);
        if (index != _selected)
        {
            _selected = index;
            Invalidate();
        }
    }

    protected override void Draw(Graphics g)
    {
        _boxes.Clear();
        if (_stages.Count == 0)
        {
            return;
        }

        const float arrow = 18f;
        var available = ClientSize.Width - 16f;
        var boxWidth = Math.Max(96f, (available - (arrow * (_stages.Count - 1))) / _stages.Count);
        var boxHeight = ClientSize.Height - 16f;
        var x = 8f;
        for (var i = 0; i < _stages.Count; i++)
        {
            var stage = _stages[i];
            var box = new RectangleF(x, 8, boxWidth, boxHeight);
            _boxes.Add(box);
            var selected = i == _selected;
            var hover = i == _hover;
            FillRounded(g, box, 8, selected ? Color.FromArgb(255, 246, 205) : Color.White, selected || hover ? _color : UiTheme.Border, selected ? 2.5f : hover ? 2f : 1f);

            // 段の番号と名前
            var title = new RectangleF(box.X + 6, box.Y + 4, box.Width - 12, 20);
            DrawText(g, $"{i + 1}. {stage.Name}", UiTheme.BoldFont, _color, title, wrap: false);

            // 本物か図解か
            var badge = _badge(stage);
            if (badge.Length > 0)
            {
                var real = badge.StartsWith("本物", StringComparison.Ordinal);
                var defined = badge.StartsWith("定義", StringComparison.Ordinal);
                var badgeRect = new RectangleF(box.X + 6, box.Y + 26, Math.Min(box.Width - 12, 92), 16);
                var fore = real ? UiTheme.Ok : defined ? Color.FromArgb(120, 60, 180) : UiTheme.Muted;
                FillRounded(g, badgeRect, 8, real ? Color.FromArgb(220, 242, 228) : defined ? Color.FromArgb(236, 226, 248) : Color.FromArgb(242, 242, 242), fore);
                DrawCenteredText(g, badge, UiTheme.SmallFont, fore, badgeRect);
            }

            // 入力 → 出力
            DrawText(g, stage.Input + "\n→ " + stage.Output, UiTheme.SmallFont, UiTheme.Muted, new RectangleF(box.X + 6, box.Y + 46, box.Width - 10, box.Height - 48));

            if (i < _stages.Count - 1)
            {
                Arrow(g, _color, new PointF(box.Right + 2, box.Y + (box.Height / 2)), new PointF(box.Right + arrow - 2, box.Y + (box.Height / 2)));
            }

            x += boxWidth + arrow;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        var hit = _boxes.FindIndex(b => b.Contains(e.Location));
        if (hit != _hover)
        {
            _hover = hit;
            Cursor = hit < 0 ? Cursors.Default : Cursors.Hand;
            Invalidate();
        }
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        base.OnMouseLeave(e);
        _hover = -1;
        Invalidate();
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var hit = _boxes.FindIndex(b => b.Contains(e.Location));
        if (hit >= 0)
        {
            _selected = hit;
            Invalidate();
            StageClicked?.Invoke(this, _stages[hit]);
        }
    }

    /// <summary>今の段の説明（画面の下に出す）。</summary>
    public PipelineStage? SelectedStage => _selected >= 0 && _selected < _stages.Count ? _stages[_selected] : null;
}
