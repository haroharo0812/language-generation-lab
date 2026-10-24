using LangGenLab.Core.Models;
using TreeNode = LangGenLab.Core.Models.TreeNode;

namespace LangGenLab.App.Diagrams;

/// <summary>
/// 構文木の図: ノードを箱で描き、親子を線でつなぐ（字下げ型のレイアウト。深い木でも横に広がりすぎない）。
/// 箱の色はノードの役割（宣言・文・式・トークン）。コードの行を選ぶと、その行を含むノードが光る。
/// 箱を押すと、その下を畳む／広げる。
/// </summary>
internal sealed class TreeDiagram : DiagramControl
{
    private const float RowHeight = 24f;
    private const float Indent = 22f;
    private readonly List<(TreeNode Node, int Depth, RectangleF Rect, int Parent)> _rows = [];
    private readonly HashSet<TreeNode> _collapsed = [];
    private TreeNode? _root;
    private bool _hideTokens;
    private int _selectedLine;

    public event EventHandler<int>? LineClicked;

    public void SetTree(TreeNode? root, bool hideTokens)
    {
        _root = root;
        _hideTokens = hideTokens;
        _collapsed.Clear();
        AutoScrollPosition = Point.Empty;
        Layout();
        Invalidate();
    }

    public void SetHideTokens(bool hide)
    {
        _hideTokens = hide;
        Layout();
        Invalidate();
    }

    public void SelectLine(int line)
    {
        _selectedLine = line;
        Invalidate();

        // 選んだ行から始まる最初のノードが見えるように、スクロールする
        var row = _rows.FirstOrDefault(r => r.Node.StartLine == line);
        if (row.Node is not null)
        {
            var y = (int)row.Rect.Y;
            if (y < -AutoScrollPosition.Y || y > -AutoScrollPosition.Y + ClientSize.Height - 40)
            {
                AutoScrollPosition = new Point(-AutoScrollPosition.X, Math.Max(0, y - 60));
            }
        }
    }

    public static bool IsTokenNode(TreeNode node) =>
        node.Children.Count == 0 && (node.Kind.EndsWith("Token", StringComparison.Ordinal) || node.Kind.EndsWith("Keyword", StringComparison.Ordinal));

    private new void Layout()
    {
        _rows.Clear();
        if (_root is null)
        {
            AutoScrollMinSize = Size.Empty;
            return;
        }

        using var g = CreateGraphics();
        var maxRight = 300f;
        Visit(_root, 0, -1);
        AutoScrollMinSize = new Size((int)maxRight + 20, (int)((_rows.Count * RowHeight) + 20));

        void Visit(TreeNode node, int depth, int parent)
        {
            if (_hideTokens && IsTokenNode(node))
            {
                return;
            }

            var text = NodeText(node);
            var width = g.MeasureString(text, UiTheme.CodeSmallFont).Width + 14;
            var rect = new RectangleF(8 + (depth * Indent), 8 + (_rows.Count * RowHeight), width, RowHeight - 5);
            var index = _rows.Count;
            _rows.Add((node, depth, rect, parent));
            maxRight = Math.Max(maxRight, rect.Right);
            if (_collapsed.Contains(node))
            {
                return;
            }

            foreach (var child in node.Children)
            {
                Visit(child, depth + 1, index);
            }
        }
    }

    private string NodeText(TreeNode node)
    {
        var lines = node.StartLine > 0 ? (node.EndLine > node.StartLine ? $"  [{node.StartLine}-{node.EndLine}]" : $"  [{node.StartLine}]") : "";
        var fold = _collapsed.Contains(node) ? $"  ＋{node.Count() - 1}" : "";
        var label = node.Label.Length > 0 ? "  " + node.Label : "";
        return node.Kind + label + lines + fold;
    }

    private static (Color Back, Color Fore) Colors(TreeNode node)
    {
        var kind = node.Kind;
        if (IsTokenNode(node))
        {
            return (Color.FromArgb(243, 243, 243), Color.FromArgb(110, 110, 110));
        }

        if (kind.Contains("Declaration", StringComparison.Ordinal) || kind.Contains("Def", StringComparison.Ordinal) || kind.Contains("Class", StringComparison.Ordinal)
            || kind.Contains("Method", StringComparison.Ordinal) || kind.Contains("Function", StringComparison.Ordinal) || kind is "CLASS" or "METHOD" or "VARIABLE" or "COMPILATION_UNIT")
        {
            return (Color.FromArgb(222, 233, 252), Color.FromArgb(0, 60, 150));
        }

        if (kind.Contains("Statement", StringComparison.Ordinal) || kind.Contains("Block", StringComparison.Ordinal) || kind is "For" or "If" or "While" or "Return" or "Match" or "Assign" or "AugAssign" or "Expr"
            || kind.EndsWith("_LOOP", StringComparison.Ordinal) || kind is "IF" or "BLOCK" or "RETURN" or "SWITCH" or "SWITCH_EXPRESSION" or "EXPRESSION_STATEMENT")
        {
            return (Color.FromArgb(226, 242, 226), Color.FromArgb(30, 100, 40));
        }

        if (kind.Contains("Expression", StringComparison.Ordinal) || kind.Contains("Literal", StringComparison.Ordinal) || kind.Contains("Name", StringComparison.Ordinal)
            || kind is "Call" or "BinOp" or "Constant" or "Compare" or "Attribute" || kind.EndsWith("_LITERAL", StringComparison.Ordinal) || kind is "IDENTIFIER" or "METHOD_INVOCATION" or "MEMBER_SELECT")
        {
            return (Color.FromArgb(253, 238, 220), Color.FromArgb(150, 80, 0));
        }

        return (Color.White, Color.FromArgb(40, 40, 40));
    }

    protected override void Draw(Graphics g)
    {
        if (_root is null)
        {
            DrawText(g, "まだ構文木がありません。［生成する］を押してください。", UiTheme.BaseFont, UiTheme.Muted, new RectangleF(10, 10, 600, 30));
            return;
        }

        // 見えている範囲だけ描く（大きな木でも軽く）
        var top = -AutoScrollPosition.Y - RowHeight;
        var bottom = -AutoScrollPosition.Y + ClientSize.Height + RowHeight;
        using var linePen = new Pen(Color.FromArgb(185, 192, 202));
        for (var i = 0; i < _rows.Count; i++)
        {
            var (node, _, rect, parentIndex) = _rows[i];

            // 親への線（親の箱の左下から、この箱の左の中央へ）
            {
                if (parentIndex >= 0)
                {
                    var parent = _rows[parentIndex].Rect;
                    var px = parent.X + 8;
                    if (!(parent.Bottom > bottom && rect.Y > bottom) && !(rect.Bottom < top))
                    {
                        g.DrawLine(linePen, px, Math.Max(parent.Bottom, top), px, rect.Y + (rect.Height / 2));
                        g.DrawLine(linePen, px, rect.Y + (rect.Height / 2), rect.X, rect.Y + (rect.Height / 2));
                    }
                }
            }

            if (rect.Bottom < top || rect.Y > bottom)
            {
                continue;
            }

            var (back, fore) = Colors(node);
            var contains = _selectedLine > 0 && node.StartLine <= _selectedLine && _selectedLine <= node.EndLine;
            var starts = _selectedLine > 0 && node.StartLine == _selectedLine;
            if (starts)
            {
                back = UiTheme.Highlight;
            }

            FillRounded(g, rect, 4, back, contains ? UiTheme.Caution : Color.FromArgb(200, 206, 214), contains ? 1.6f : 1f);
            DrawText(g, NodeText(node), UiTheme.CodeSmallFont, fore, new RectangleF(rect.X + 6, rect.Y + 3, rect.Width, rect.Height), wrap: false);
        }
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        var p = ToDiagram(e.Location);
        var hit = _rows.FirstOrDefault(r => r.Rect.Contains(p));
        if (hit.Node is null)
        {
            return;
        }

        if (hit.Node.Children.Count > 0 && e.Button == MouseButtons.Left && ModifierKeys == Keys.None)
        {
            if (!_collapsed.Remove(hit.Node))
            {
                _collapsed.Add(hit.Node);
            }

            Layout();
            Invalidate();
        }

        if (hit.Node.StartLine > 0)
        {
            LineClicked?.Invoke(this, hit.Node.StartLine);
        }
    }
}
