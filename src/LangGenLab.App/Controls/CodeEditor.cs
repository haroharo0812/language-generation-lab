using System.Globalization;
using System.Text;
using LangGenLab.Core.Models;

namespace LangGenLab.App.Controls;

/// <summary>
/// コードを書く・読む欄。左に行番号（解説のある行には ● を付ける）、本文は字句の種類で色分けする。
/// 色分けは本アプリの字句解析（DB の定義に基づく）の結果を使うので、定義が増えれば色も変わる。
/// </summary>
internal sealed class CodeEditor : UserControl
{
    private readonly RichTextBox _text;
    private readonly Panel _gutter;
    private HashSet<int> _noteLines = [];
    private int _caretLine = 1;
    private bool _suppress;

    public CodeEditor()
    {
        _text = new RichTextBox
        {
            Dock = DockStyle.Fill,
            Font = UiTheme.CodeFont,
            WordWrap = false,
            AcceptsTab = true,
            BorderStyle = BorderStyle.None,
            ScrollBars = RichTextBoxScrollBars.Both,
            DetectUrls = false,
            HideSelection = false,
        };
        _gutter = new DoubleBufferedPanel { Dock = DockStyle.Left, Width = 46, BackColor = Color.FromArgb(242, 245, 249) };
        _gutter.Paint += PaintGutter;
        _text.VScroll += (_, _) => _gutter.Invalidate();
        _text.TextChanged += (_, _) =>
        {
            _gutter.Invalidate();
            if (!_suppress)
            {
                CodeEdited?.Invoke(this, EventArgs.Empty);
            }
        };
        _text.SelectionChanged += (_, _) =>
        {
            var line = _text.GetLineFromCharIndex(_text.SelectionStart) + 1;
            if (line != _caretLine)
            {
                _caretLine = line;
                _gutter.Invalidate();
                if (!_suppress)
                {
                    CaretLineChanged?.Invoke(this, line);
                }
            }
        };
        Controls.Add(_text);
        Controls.Add(_gutter);
        BorderStyle = BorderStyle.FixedSingle;
    }

    public event EventHandler<int>? CaretLineChanged;

    public event EventHandler? CodeEdited;

    public string Code
    {
        get => _text.Text.Replace("\r\n", "\n", StringComparison.Ordinal);
        set
        {
            _suppress = true;
            _text.Text = value;
            _caretLine = 1;
            _suppress = false;
            _gutter.Invalidate();
        }
    }

    public bool ReadOnly
    {
        get => _text.ReadOnly;
        set
        {
            _text.ReadOnly = value;
            _text.BackColor = Color.White;
        }
    }

    public int CaretLine => _caretLine;

    public RichTextBox TextBox => _text;

    public void SetNoteLines(IEnumerable<int> lines)
    {
        _noteLines = lines.ToHashSet();
        _gutter.Invalidate();
    }

    /// <summary>行へ移動して、その行を選ぶ（解説や図から押されたとき）。</summary>
    public void GoToLine(int line)
    {
        var index = _text.GetFirstCharIndexFromLine(Math.Max(0, line - 1));
        if (index < 0)
        {
            return;
        }

        _suppress = true;
        _text.Select(index, 0);
        _text.ScrollToCaret();
        _caretLine = line;
        _suppress = false;
        _gutter.Invalidate();
    }

    /// <summary>字句の列で色を付ける（RTF をまとめて作って一度に入れる。1 文字ずつ色を付けるより速い）。</summary>
    public void Colorize(IReadOnlyList<Token> tokens)
    {
        var kinds = Enum.GetValues<TokenKind>();
        var rtf = new StringBuilder();
        rtf.Append(@"{\rtf1\ansi\deff0{\fonttbl{\f0\fmodern ").Append(UiTheme.CodeFont.Name).Append(";}}{\\colortbl ;");
        foreach (var kind in kinds)
        {
            var c = UiTheme.TokenColor(kind);
            rtf.Append(CultureInfo.InvariantCulture, $"\\red{c.R}\\green{c.G}\\blue{c.B};");
        }

        rtf.Append(CultureInfo.InvariantCulture, $"}}\\f0\\fs{(int)Math.Round(UiTheme.CodeFont.SizeInPoints * 2)} ");
        foreach (var token in tokens)
        {
            var color = Array.IndexOf(kinds, token.Kind) + 1;
            var bold = token.Kind == TokenKind.Reserved;
            rtf.Append(CultureInfo.InvariantCulture, $"\\cf{color}{(bold ? "\\b " : " ")}");
            foreach (var ch in token.Text)
            {
                switch (ch)
                {
                    case '\\':
                        rtf.Append(@"\\");
                        break;
                    case '{':
                        rtf.Append(@"\{");
                        break;
                    case '}':
                        rtf.Append(@"\}");
                        break;
                    case '\n':
                        rtf.Append(@"\par ");
                        break;
                    case '\r':
                        break;
                    case '\t':
                        rtf.Append(@"\tab ");
                        break;
                    default:
                        if (ch > 127)
                        {
                            rtf.Append(CultureInfo.InvariantCulture, $"\\u{(short)ch}?");
                        }
                        else
                        {
                            rtf.Append(ch);
                        }

                        break;
                }
            }

            if (bold)
            {
                rtf.Append(@"\b0 ");
            }
        }

        rtf.Append('}');
        var selection = _text.SelectionStart;
        _suppress = true;
        _text.Rtf = rtf.ToString();
        _text.SelectionStart = Math.Min(selection, _text.TextLength);
        _suppress = false;
        _gutter.Invalidate();
    }

    private void PaintGutter(object? sender, PaintEventArgs e)
    {
        var g = e.Graphics;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        var first = _text.GetLineFromCharIndex(_text.GetCharIndexFromPosition(new Point(2, 2)));
        var lineCount = Math.Max(1, _text.Lines.Length);
        using var muted = new SolidBrush(UiTheme.Muted);
        using var accent = new SolidBrush(UiTheme.Caution);
        using var current = new SolidBrush(UiTheme.Highlight);
        for (var line = first; line < lineCount; line++)
        {
            var index = _text.GetFirstCharIndexFromLine(line);
            if (index < 0)
            {
                break;
            }

            var y = _text.GetPositionFromCharIndex(index).Y;
            if (y > _gutter.Height)
            {
                break;
            }

            var number = line + 1;
            if (number == _caretLine)
            {
                g.FillRectangle(current, 0, y, _gutter.Width, UiTheme.CodeFont.Height);
            }

            if (_noteLines.Contains(number))
            {
                g.DrawString("●", UiTheme.SmallFont, accent, 2, y + 1);
            }

            var text = number.ToString(CultureInfo.InvariantCulture);
            var size = g.MeasureString(text, UiTheme.CodeSmallFont);
            g.DrawString(text, UiTheme.CodeSmallFont, muted, _gutter.Width - size.Width - 4, y + 1);
        }
    }

    private sealed class DoubleBufferedPanel : Panel
    {
        public DoubleBufferedPanel()
        {
            DoubleBuffered = true;
        }
    }
}
