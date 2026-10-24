using System.Diagnostics;
using LangGenLab.Core.Models;

namespace LangGenLab.App;

/// <summary>画面全体の色とフォント、繰り返し使う部品の作り方。</summary>
internal static class UiTheme
{
    public static readonly Color Accent = Color.FromArgb(11, 83, 148);
    public static readonly Color AccentLight = Color.FromArgb(232, 240, 250);
    public static readonly Color Border = Color.FromArgb(206, 214, 224);
    public static readonly Color Surface = Color.White;
    public static readonly Color Canvas = Color.FromArgb(247, 249, 252);
    public static readonly Color Muted = Color.FromArgb(100, 108, 118);
    public static readonly Color Warn = Color.FromArgb(176, 42, 42);
    public static readonly Color Ok = Color.FromArgb(20, 120, 70);
    public static readonly Color Caution = Color.FromArgb(190, 110, 0);
    public static readonly Color Highlight = Color.FromArgb(255, 238, 170);

    public static Font BaseFont { get; } = new("Yu Gothic UI", 9F);
    public static Font SmallFont { get; } = new("Yu Gothic UI", 8F);
    public static Font BoldFont { get; } = new("Yu Gothic UI", 9F, FontStyle.Bold);
    public static Font HeadingFont { get; } = new("Yu Gothic UI", 12F, FontStyle.Bold);
    public static Font SubHeadingFont { get; } = new("Yu Gothic UI", 10F, FontStyle.Bold);

    /// <summary>コードの表示。Yu Gothic や MS Gothic は \ を ¥ で描くので、コードには Cascadia Mono（無ければ Consolas）を使う。</summary>
    public static Font CodeFont { get; } = CreateCodeFont(9.5F);

    public static Font CodeSmallFont { get; } = CreateCodeFont(8.5F);

    private static Font CreateCodeFont(float size)
    {
        using var probe = new Font("Cascadia Mono", size);
        return probe.Name == "Cascadia Mono" ? new Font("Cascadia Mono", size) : new Font("Consolas", size);
    }

    public static Color VendorColor(Vendor vendor) => vendor switch
    {
        Vendor.Microsoft => Color.FromArgb(0, 103, 184),
        Vendor.Oracle => Color.FromArgb(199, 70, 52),
        _ => Color.FromArgb(46, 125, 50),
    };

    public static Color VendorLight(Vendor vendor) => vendor switch
    {
        Vendor.Microsoft => Color.FromArgb(225, 238, 250),
        Vendor.Oracle => Color.FromArgb(251, 231, 227),
        _ => Color.FromArgb(228, 243, 229),
    };

    /// <summary>字句の種類ごとの色（字句の図・コードの色分け・凡例で共通）。</summary>
    public static Color TokenColor(TokenKind kind) => kind switch
    {
        TokenKind.Reserved => Color.FromArgb(0, 70, 190),
        TokenKind.Contextual => Color.FromArgb(120, 60, 180),
        TokenKind.Future => Color.FromArgb(150, 110, 0),
        TokenKind.Operator => Color.FromArgb(90, 90, 90),
        TokenKind.Identifier => Color.FromArgb(20, 20, 20),
        TokenKind.Number => Color.FromArgb(0, 128, 110),
        TokenKind.String => Color.FromArgb(165, 50, 30),
        TokenKind.Comment => Color.FromArgb(70, 130, 70),
        _ => Color.FromArgb(150, 150, 150),
    };

    public static Color TokenBack(TokenKind kind) => kind switch
    {
        TokenKind.Reserved => Color.FromArgb(222, 233, 252),
        TokenKind.Contextual => Color.FromArgb(236, 226, 248),
        TokenKind.Future => Color.FromArgb(250, 240, 205),
        TokenKind.Operator => Color.FromArgb(236, 236, 236),
        TokenKind.Identifier => Color.FromArgb(255, 255, 255),
        TokenKind.Number => Color.FromArgb(216, 242, 236),
        TokenKind.String => Color.FromArgb(250, 228, 220),
        TokenKind.Comment => Color.FromArgb(226, 242, 226),
        _ => Color.FromArgb(244, 244, 244),
    };

    public static string TokenLabel(TokenKind kind) => kind switch
    {
        TokenKind.Reserved => "予約語",
        TokenKind.Contextual => "文脈キーワード",
        TokenKind.Future => "将来の予約",
        TokenKind.Operator => "演算子・区切り",
        TokenKind.Identifier => "識別子（名前）",
        TokenKind.Number => "数値",
        TokenKind.String => "文字列",
        TokenKind.Comment => "コメント",
        TokenKind.NewLine => "改行",
        TokenKind.Whitespace => "空白",
        _ => "その他",
    };

    public static Label Heading(string text) => new()
    {
        Text = text,
        Font = HeadingFont,
        ForeColor = Accent,
        AutoSize = true,
        Margin = new Padding(0, 0, 0, 4),
    };

    public static Label Caption(string text) => new()
    {
        Text = text,
        Font = BaseFont,
        ForeColor = Muted,
        AutoSize = true,
    };

    public static Button PrimaryButton(string text, int width = 150)
    {
        var button = new Button
        {
            Text = text,
            Width = width,
            Height = 30,
            FlatStyle = FlatStyle.Standard,
            Font = BoldFont,
            UseVisualStyleBackColor = false,
        };

        // 色を塗るボタンは、無効にしても見た目が変わらず「押せそう」に見えるので、有効・無効に合わせて塗り替える
        void Apply()
        {
            button.BackColor = button.Enabled ? Accent : Color.FromArgb(206, 212, 220);
            button.ForeColor = button.Enabled ? Color.White : Color.FromArgb(118, 124, 132);
        }

        button.EnabledChanged += (_, _) => Apply();
        Apply();
        return button;
    }

    public static Button SecondaryButton(string text, int width = 120) => new()
    {
        Text = text,
        Width = width,
        Height = 30,
        FlatStyle = FlatStyle.System,
        Font = BaseFont,
    };

    public static DataGridView Grid()
    {
        var grid = new DataGridView
        {
            Dock = DockStyle.Fill,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            ReadOnly = true,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            BackgroundColor = Surface,
            BorderStyle = BorderStyle.FixedSingle,
            AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.None,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize,
            Font = BaseFont,
        };
        grid.ColumnHeadersDefaultCellStyle.Font = BoldFont;
        grid.ColumnHeadersDefaultCellStyle.BackColor = AccentLight;
        grid.EnableHeadersVisualStyles = false;
        grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(205, 223, 245);
        grid.DefaultCellStyle.SelectionForeColor = Color.Black;
        grid.RowTemplate.Height = 24;
        return grid;
    }

    public static DataGridViewTextBoxColumn TextColumn(string name, string header, int width, bool fill = false) => new()
    {
        Name = name,
        HeaderText = header,
        Width = width,
        AutoSizeMode = fill ? DataGridViewAutoSizeColumnMode.Fill : DataGridViewAutoSizeColumnMode.None,
        SortMode = DataGridViewColumnSortMode.Automatic,
    };

    public static TextBox ReadOnlyText(bool code = false) => new()
    {
        ReadOnly = true,
        Multiline = true,
        ScrollBars = ScrollBars.Both,
        WordWrap = !code,
        BackColor = Surface,
        Font = code ? CodeFont : BaseFont,
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.FixedSingle,
    };

    /// <summary>公式ページをブラウザーで開く（https だけ）。</summary>
    public static void OpenUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    /// <summary>実行ファイルに埋め込んだアイコンをウィンドウにも使う。</summary>
    public static void ApplyAppIcon(Form form)
    {
        try
        {
            form.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        }
        catch (ArgumentException)
        {
            // アイコンが取れなくても動作には影響させない
        }
    }

    /// <summary>角の丸い四角形の道筋。図の箱に使う。</summary>
    public static System.Drawing.Drawing2D.GraphicsPath RoundedRect(RectangleF r, float radius)
    {
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        var d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}
