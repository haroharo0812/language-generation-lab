using System.Globalization;
using LangGenLab.Core.Catalog;
using LangGenLab.Core.Models;

namespace LangGenLab.App.Views;

/// <summary>⑦ 更新履歴: 反映した定義の変化（t_change_history）と、取得の記録（t_fetch_run）を見る。</summary>
internal sealed class ChangeHistoryView : UserControl
{
    private readonly AppServices _services;
    private readonly DataGridView _runs = UiTheme.Grid();
    private readonly DataGridView _history = UiTheme.Grid();
    private readonly ComboBox _language = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly ComboBox _change = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
    private readonly TextBox _search = new() { Width = 200, PlaceholderText = "語・版・機能で絞り込む" };
    private readonly Label _count = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(8, 6, 0, 0) };
    private List<HistoryEntry> _entries = [];

    public ChangeHistoryView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;
        _language.Items.Add("（すべての言語）");
        foreach (var lang in LanguageCatalog.All)
        {
            _language.Items.Add(lang);
        }

        _language.SelectedIndex = 0;
        _change.Items.AddRange(["（すべての変化）", ChangeType.Added, ChangeType.Removed, ChangeType.Changed, ChangeType.Moved, ChangeType.Initial]);
        _change.SelectedIndex = 0;

        _runs.Columns.Add(UiTheme.TextColumn("id", "回", 50));
        _runs.Columns.Add(UiTheme.TextColumn("start", "取得した日時", 140));
        _runs.Columns.Add(UiTheme.TextColumn("by", "実行した人", 100));
        _runs.Columns.Add(UiTheme.TextColumn("src", "取得元", 60));
        _runs.Columns.Add(UiTheme.TextColumn("ok", "成功", 50));
        _runs.Columns.Add(UiTheme.TextColumn("ng", "失敗", 50));
        _runs.Columns.Add(UiTheme.TextColumn("diff", "差分", 60));
        _runs.Columns.Add(UiTheme.TextColumn("applied", "反映", 60));
        _runs.Columns.Add(UiTheme.TextColumn("note", "まとめ", 200, fill: true));

        _history.Columns.Add(UiTheme.TextColumn("at", "反映した日時", 140));
        _history.Columns.Add(UiTheme.TextColumn("lang", "言語", 90));
        _history.Columns.Add(UiTheme.TextColumn("kind", "種類", 60));
        _history.Columns.Add(UiTheme.TextColumn("change", "変化", 70));
        _history.Columns.Add(UiTheme.TextColumn("cat", "区分・版", 120));
        _history.Columns.Add(UiTheme.TextColumn("key", "語・版・機能", 330, fill: true));
        _history.Columns.Add(UiTheme.TextColumn("old", "前", 160));
        _history.Columns.Add(UiTheme.TextColumn("new", "後", 200));
        _history.Columns.Add(UiTheme.TextColumn("src", "取得元", 110));
        _history.Columns.Add(UiTheme.TextColumn("by", "反映した人", 90));
        _history.Columns.Add(UiTheme.TextColumn("run", "回", 40));

        var filter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, Padding = new Padding(0, 3, 0, 0) };
        filter.Controls.Add(new Label { Text = "定義の変更履歴", AutoSize = true, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent, Margin = new Padding(0, 6, 8, 0) });
        filter.Controls.AddRange([_language, _change, _search, _count]);
        _language.SelectedIndexChanged += (_, _) => Fill();
        _change.SelectedIndexChanged += (_, _) => Fill();
        _search.TextChanged += (_, _) => Fill();

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_runs);
        split.Panel1.Controls.Add(new Label { Text = "取得の記録（STEP 1 を実行するたびに 1 行）", Dock = DockStyle.Top, Height = 22, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent, Padding = new Padding(2, 4, 0, 0) });
        split.Panel2.Controls.Add(_history);
        split.Panel2.Controls.Add(filter);
        Controls.Add(split);
        Load += (_, _) => split.SplitterDistance = Math.Max(120, split.Height * 30 / 100);
        _services.DefinitionsChanged += (_, _) => LoadState();
    }

    public void LoadState()
    {
        _runs.Rows.Clear();
        foreach (var r in _services.Definitions.GetRuns())
        {
            _runs.Rows.Add(r.Id, r.StartedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), r.TriggeredBy, r.SourceCount, r.OkCount, r.FailCount, r.DiffCount, r.AppliedCount, r.Note);
        }

        _entries = _services.Definitions.GetHistory();
        Fill();
    }

    private void Fill()
    {
        var lang = _language.SelectedItem as LanguageInfo;
        var change = _change.SelectedIndex <= 0 ? null : _change.SelectedItem as string;
        var word = _search.Text.Trim();
        var rows = _entries.Where(e => lang is null || e.LangCode == lang.Code)
            .Where(e => change is null || e.ChangeType == change)
            .Where(e => word.Length == 0 || e.Key.Contains(word, StringComparison.OrdinalIgnoreCase) || e.Category.Contains(word, StringComparison.OrdinalIgnoreCase))
            .ToList();
        _history.SuspendLayout();
        _history.Rows.Clear();
        foreach (var e in rows)
        {
            var index = _history.Rows.Add(e.ChangedAt.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), LanguageCatalog.Find(e.LangCode)?.Name ?? e.LangCode,
                e.ChangeType == ChangeType.Initial ? "まとめ" : e.Kind switch { RecordKind.Item => "字句", RecordKind.Version => "版", _ => "機能" }, e.ChangeType, e.Category, e.Key, e.OldValue, e.NewValue, e.SourceCode, e.ChangedBy,
                e.RunId?.ToString(CultureInfo.InvariantCulture) ?? "");
            _history.Rows[index].DefaultCellStyle.ForeColor = e.ChangeType switch
            {
                ChangeType.Added => UiTheme.Ok,
                ChangeType.Removed => UiTheme.Warn,
                ChangeType.Initial => UiTheme.Muted,
                _ => Color.Black,
            };
        }

        _history.ResumeLayout();
        _count.Text = $"{rows.Count} 件（全 {_entries.Count} 件）";
    }
}
