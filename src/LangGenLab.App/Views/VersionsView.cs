using System.Globalization;
using LangGenLab.App.Diagrams;
using LangGenLab.Core.Models;

namespace LangGenLab.App.Views;

/// <summary>⑤ 版の歴史: 公式から取り込んだ版を年表で見て、版を押すとその版で入った機能（公式の一覧）を出す。</summary>
internal sealed class VersionsView : UserControl
{
    private readonly AppServices _services;
    private readonly Label _title = new() { Dock = DockStyle.Top, Height = 26, Font = UiTheme.HeadingFont, ForeColor = UiTheme.Accent, Padding = new Padding(12, 2, 0, 0) };
    private readonly CheckBox _majorOnly = new() { Text = "大きな版だけ（修正版・プレビューを隠す）", AutoSize = true, Checked = true, Margin = new Padding(12, 6, 0, 0) };
    private readonly Label _summary = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(12, 7, 0, 0) };
    private readonly TimelineDiagram _timeline = new() { Dock = DockStyle.Fill };
    private readonly DataGridView _versions = UiTheme.Grid();
    private readonly DataGridView _features = UiTheme.Grid();
    private readonly Label _featureTitle = new() { Dock = DockStyle.Top, Height = 22, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent };
    private LanguageInfo? _language;
    private List<VersionInfo> _all = [];
    private List<FeatureInfo> _allFeatures = [];

    public VersionsView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;
        _versions.Columns.Add(UiTheme.TextColumn("ver", "版", 110));
        _versions.Columns.Add(UiTheme.TextColumn("date", "公開日", 90));
        _versions.Columns.Add(UiTheme.TextColumn("ch", "種類", 110));
        _versions.Columns.Add(UiTheme.TextColumn("detail", "補足", 200, fill: true));
        _versions.Columns.Add(UiTheme.TextColumn("url", "公式ページ", 140));
        _features.Columns.Add(UiTheme.TextColumn("ver", "版", 80));
        _features.Columns.Add(UiTheme.TextColumn("title", "機能（公式の一覧の見出し）", 400, fill: true));
        _features.Columns.Add(UiTheme.TextColumn("sum", "補足", 140));
        _features.Columns.Add(UiTheme.TextColumn("url", "公式ページ", 220));

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32 };
        bar.Controls.Add(_majorOnly);
        bar.Controls.Add(_summary);

        var lower = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 6 };
        lower.Panel1.Controls.Add(_versions);
        lower.Panel1.Controls.Add(new Label { Text = "版の一覧（DB）", Dock = DockStyle.Top, Height = 22, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent });
        lower.Panel2.Controls.Add(_features);
        lower.Panel2.Controls.Add(_featureTitle);
        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_timeline);
        split.Panel2.Controls.Add(lower);
        Controls.Add(split);
        Controls.Add(bar);
        Controls.Add(_title);
        Load += (_, _) =>
        {
            split.SplitterDistance = Math.Max(260, split.Height * 48 / 100);
            lower.SplitterDistance = Math.Max(300, lower.Width * 45 / 100);
        };

        _majorOnly.CheckedChanged += (_, _) => Fill();
        _timeline.VersionClicked += (_, v) => ShowFeatures(v.Version);
        _versions.SelectionChanged += (_, _) =>
        {
            if (_versions.CurrentRow?.Cells["ver"].Value is string v)
            {
                _timeline.Select(v);
                ShowFeatures(v);
            }
        };
        _versions.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                UiTheme.OpenUrl(_versions.Rows[e.RowIndex].Cells["url"].Value as string);
            }
        };
        _features.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                UiTheme.OpenUrl(_features.Rows[e.RowIndex].Cells["url"].Value as string);
            }
        };
        _services.DefinitionsChanged += (_, _) =>
        {
            if (_language is not null)
            {
                SetLanguage(_language);
            }
        };
    }

    public void SetLanguage(LanguageInfo language)
    {
        _language = language;
        _title.Text = $"{language.Name} の版の歴史（公式から取り込んだ定義）";
        _all = _services.Definitions.GetVersions(language.Code);
        _allFeatures = _services.Definitions.GetFeatures(language.Code);
        Fill();
    }

    private void Fill()
    {
        if (_language is null)
        {
            return;
        }

        var shown = _majorOnly.Checked
            ? _all.Where(v => VersionOrder.IsMajor(v.Version) && v.Channel is not ("プレビュー" or "修正版" or "セキュリティ修正")).ToList()
            : _all;
        _timeline.SetVersions(shown, UiTheme.VendorColor(_language.Vendor));
        _versions.SuspendLayout();
        _versions.Rows.Clear();
        foreach (var v in shown)
        {
            _versions.Rows.Add(v.Version, v.ReleasedOn?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "", v.Channel, v.Detail, v.DocUrl);
        }

        _versions.ResumeLayout();
        var latest = _all.FirstOrDefault(v => v.Channel is "安定版" or "LTS" or "" or "保守（バグ修正）");
        _summary.Text = $"版 {_all.Count} 件（表示 {shown.Count} 件）・機能 {_allFeatures.Count} 件。いちばん新しい正式版: {latest?.Version ?? "－"}";
        ShowFeatures(shown.FirstOrDefault()?.Version);
    }

    private void ShowFeatures(string? version)
    {
        var rows = version is null ? [] : _allFeatures.Where(f => f.Version == version || f.Version.StartsWith(version + "（", StringComparison.Ordinal)).ToList();
        _featureTitle.Text = rows.Count == 0
            ? $"版 {version} の機能: 公式の一覧に記載がありません（この言語は機能の一覧を取り込んでいないか、この版の記載が無い）"
            : $"版 {version} で入った機能（{rows.Count} 件）";
        _features.SuspendLayout();
        _features.Rows.Clear();
        foreach (var f in rows)
        {
            _features.Rows.Add(f.Version, f.Title, f.Summary, f.DocUrl);
        }

        _features.ResumeLayout();
    }
}
