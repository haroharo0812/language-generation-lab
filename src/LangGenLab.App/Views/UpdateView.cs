using System.Globalization;
using LangGenLab.Core.Catalog;
using LangGenLab.Core.Models;
using LangGenLab.Core.Sources;

namespace LangGenLab.App.Views;

/// <summary>
/// ⑥ 定義の更新（手動）。STEP 1 で公式ページを取って差分を見て、STEP 2 で選んだ差分だけを反映する。
/// 反映した内容は ⑦ 更新履歴に残る。自動では何も変えない。
/// </summary>
internal sealed class UpdateView : UserControl
{
    private readonly AppServices _services;
    private readonly DataGridView _sources = UiTheme.Grid();
    private readonly DataGridView _diffs = UiTheme.Grid();
    private readonly Button _fetch = UiTheme.PrimaryButton("STEP 1　公式から取得して差分を見る", 260);
    private readonly Button _cancel = UiTheme.SecondaryButton("中止", 70);
    private readonly Button _apply = UiTheme.PrimaryButton("STEP 2　選んだ差分を反映する", 240);
    private readonly Button _checkAll = UiTheme.SecondaryButton("すべて選ぶ", 90);
    private readonly Button _checkNone = UiTheme.SecondaryButton("選択を外す", 90);
    private readonly ComboBox _scope = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 220 };
    private readonly ProgressBar _progress = new() { Width = 220, Height = 18, Margin = new Padding(8, 7, 0, 0) };
    private readonly Label _step1Result = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(8, 8, 0, 0), MaximumSize = new Size(900, 0) };
    private readonly Label _step2Result = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(8, 8, 0, 0), MaximumSize = new Size(900, 0) };
    private readonly TextBox _log = UiTheme.ReadOnlyText();
    private readonly TabControl _lowerTabs = new() { Dock = DockStyle.Fill };
    private readonly TabPage _diffPage = new("差分");
    private readonly TabPage _logPage = new("ログ");
    private CancellationTokenSource? _cts;
    private long? _runId;

    public UpdateView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;

        _scope.Items.AddRange(["すべての言語（26 取得元）", "いま選んでいる言語だけ", "印を付けた取得元だけ"]);
        _scope.SelectedIndex = 0;

        _sources.ReadOnly = false;
        _sources.Columns.Add(new DataGridViewCheckBoxColumn { Name = "on", HeaderText = "対象", Width = 44 });
        _sources.Columns.Add(UiTheme.TextColumn("lang", "言語", 90));
        _sources.Columns.Add(UiTheme.TextColumn("kind", "種類", 100));
        _sources.Columns.Add(UiTheme.TextColumn("title", "取得元（公式）", 330, fill: true));
        _sources.Columns.Add(UiTheme.TextColumn("last", "前回の取得", 130));
        _sources.Columns.Add(UiTheme.TextColumn("result", "前回の結果", 200));
        _sources.Columns.Add(UiTheme.TextColumn("count", "読めた件数", 80));
        _sources.Columns.Add(UiTheme.TextColumn("url", "公式ページ（ダブルクリックで開く）", 240));
        _sources.Columns.Add(new DataGridViewTextBoxColumn { Name = "code", Visible = false });
        foreach (DataGridViewColumn column in _sources.Columns)
        {
            column.ReadOnly = column.Name != "on";
        }

        _diffs.ReadOnly = false;
        _diffs.Columns.Add(new DataGridViewCheckBoxColumn { Name = "on", HeaderText = "反映", Width = 44 });
        _diffs.Columns.Add(UiTheme.TextColumn("lang", "言語", 90));
        _diffs.Columns.Add(UiTheme.TextColumn("kind", "定義の種類", 80));
        _diffs.Columns.Add(UiTheme.TextColumn("change", "変化", 70));
        _diffs.Columns.Add(UiTheme.TextColumn("cat", "区分・版", 110));
        _diffs.Columns.Add(UiTheme.TextColumn("key", "語・版・機能", 260, fill: true));
        _diffs.Columns.Add(UiTheme.TextColumn("old", "前", 180));
        _diffs.Columns.Add(UiTheme.TextColumn("new", "後", 180));
        _diffs.Columns.Add(UiTheme.TextColumn("blocked", "反映を止めた理由", 220));
        _diffs.Columns.Add(new DataGridViewTextBoxColumn { Name = "id", Visible = false });
        foreach (DataGridViewColumn column in _diffs.Columns)
        {
            column.ReadOnly = column.Name != "on";
        }

        var intro = new Label
        {
            Dock = DockStyle.Top,
            Height = 46,
            Padding = new Padding(12, 4, 12, 0),
            Text = "言語の仕様は常に更新されます。ここで各言語の公式ページ（Microsoft Learn・Java 言語仕様・Python の公式リポジトリなど 26 か所）を取得し、DB の定義との差分を確かめてから反映します。\n" +
                   "取得しただけでは定義は変わりません。STEP 2 で選んだ差分だけが反映され、⑦ 更新履歴に「いつ・何が・どう変わったか」が残ります。",
        };

        var step1 = new GroupBox { Text = "STEP 1　取得して差分を見る（定義はまだ変えない）", Dock = DockStyle.Top, Height = 74, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent };
        var step1Flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, Font = UiTheme.BaseFont, ForeColor = Color.Black };
        step1Flow.Controls.AddRange([_scope, _fetch, _cancel, _progress, _step1Result]);
        _scope.Margin = new Padding(0, 5, 8, 0);
        step1.Controls.Add(step1Flow);
        _cancel.Enabled = false;

        var step2 = new GroupBox { Text = "STEP 2　反映する（選んだ差分だけ）", Dock = DockStyle.Top, Height = 74, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent };
        var step2Flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, Font = UiTheme.BaseFont, ForeColor = Color.Black };
        step2Flow.Controls.AddRange([_checkAll, _checkNone, _apply, _step2Result]);
        step2.Controls.Add(step2Flow);

        _diffPage.Controls.Add(_diffs);
        _logPage.Controls.Add(_log);
        _lowerTabs.TabPages.AddRange([_diffPage, _logPage]);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_sources);
        split.Panel1.Controls.Add(new Label { Text = "取得元（各言語の公式）", Dock = DockStyle.Top, Height = 22, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent, Padding = new Padding(2, 4, 0, 0) });
        split.Panel2.Controls.Add(_lowerTabs);
        split.Panel2.Controls.Add(step2);
        Controls.Add(split);
        Controls.Add(step1);
        Controls.Add(intro);
        Load += (_, _) => split.SplitterDistance = Math.Max(180, split.Height * 40 / 100);

        _fetch.Click += async (_, _) => await FetchAsync();
        _cancel.Click += (_, _) => _cts?.Cancel();
        _apply.Click += (_, _) => Apply();
        _checkAll.Click += (_, _) => SetAllChecks(true);
        _checkNone.Click += (_, _) => SetAllChecks(false);
        _diffs.CellValueChanged += (_, _) => UpdateApplyState();
        _diffs.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_diffs.IsCurrentCellDirty)
            {
                _diffs.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _sources.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_sources.IsCurrentCellDirty)
            {
                _sources.CommitEdit(DataGridViewDataErrorContexts.Commit);
                _scope.SelectedIndex = 2;
            }
        };
        _sources.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex > 0)
            {
                UiTheme.OpenUrl(_sources.Rows[e.RowIndex].Cells["url"].Value as string);
            }
        };
    }

    /// <summary>今どの言語を選んでいるか（「いま選んでいる言語だけ」で使う）。</summary>
    public string? CurrentLanguage { get; set; }

    public Button FetchButton => _fetch;

    /// <summary>STEP 1 が終わった（上端の帯の「最終取得」を書き直すため）。</summary>
    public event EventHandler? Fetched;

    public void LoadState()
    {
        var statuses = _services.Definitions.GetSourceStatuses().ToDictionary(s => s.Code, StringComparer.Ordinal);
        var checkedCodes = _sources.Rows.Cast<DataGridViewRow>().Where(r => r.Cells["on"].Value is true).Select(r => r.Cells["code"].Value as string).ToHashSet();
        _sources.Rows.Clear();
        foreach (var source in SourceCatalog.All)
        {
            statuses.TryGetValue(source.Code, out var s);
            var lang = LanguageCatalog.Find(source.LangCode)?.Name ?? source.LangCode;
            var result = s?.LastSuccess switch
            {
                true => "成功 " + s.LastMessage,
                false => "失敗 " + s.LastMessage,
                _ => "まだ取得していない（同梱の初期定義を使用中）",
            };
            var index = _sources.Rows.Add(checkedCodes.Contains(source.Code), lang, source.KindLabel, source.Title,
                s?.LastFetchedAt?.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) ?? "", result, s?.LastFetchedAt is null ? "" : s.LastCount.ToString("N0", CultureInfo.InvariantCulture),
                source.HomeUrl, source.Code);
            if (s?.LastSuccess == false)
            {
                _sources.Rows[index].DefaultCellStyle.ForeColor = UiTheme.Warn;
            }
        }

        _runId ??= _services.Definitions.GetLatestRunId();
        if (_runId is { } run)
        {
            ShowDiffs(run);
        }
        else
        {
            UpdateApplyState();
        }
    }

    private List<SourceDefinition> TargetSources() => _scope.SelectedIndex switch
    {
        1 => SourceCatalog.All.Where(s => s.LangCode == CurrentLanguage).ToList(),
        2 => SourceCatalog.All.Where(s => _sources.Rows.Cast<DataGridViewRow>().Any(r => r.Cells["code"].Value as string == s.Code && r.Cells["on"].Value is true)).ToList(),
        _ => SourceCatalog.All.ToList(),
    };

    private async Task FetchAsync()
    {
        var targets = TargetSources();
        if (targets.Count == 0)
        {
            _step1Result.Text = "取得元が選ばれていません。上の一覧の「対象」に印を付けるか、範囲を変えてください。";
            return;
        }

        _cts = new CancellationTokenSource();
        _fetch.Enabled = false;
        _apply.Enabled = false;
        _cancel.Enabled = true;
        _progress.Maximum = targets.Count;
        _progress.Value = 0;
        _log.Clear();
        _lowerTabs.SelectedTab = _logPage;
        Log($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} 取得を始めます（{targets.Count} か所。1 か所ずつ順に取ります）");
        var progress = new Progress<UpdateProgress>(p =>
        {
            _progress.Value = Math.Min(_progress.Maximum, p.Done);
            _step1Result.Text = $"{p.Done} / {p.Total}　{p.Message}";
            if (p.Message.StartsWith("完了", StringComparison.Ordinal) || p.Message.StartsWith("失敗", StringComparison.Ordinal))
            {
                Log(p.Message);
            }
        });

        try
        {
            using var fetcher = new HttpPageFetcher();
            var service = new UpdateService(_services.Definitions, fetcher);
            var outcome = await Task.Run(() => service.FetchAsync(targets, Environment.UserName, progress, _cts.Token));
            _runId = outcome.RunId;
            Log($"終わりました: 成功 {outcome.Ok}・失敗 {outcome.Fail}・差分 {outcome.DiffCount} 件（うち反映を止めたもの {outcome.BlockedCount} 件）");
            _step1Result.Text = outcome.DiffCount == 0
                ? $"成功 {outcome.Ok}・失敗 {outcome.Fail}。差分はありません（いまの定義は公式と同じです）。"
                : $"成功 {outcome.Ok}・失敗 {outcome.Fail}。差分 {outcome.DiffCount} 件が見つかりました。下の［差分］で確かめて、STEP 2 で反映してください。";
            _step1Result.ForeColor = outcome.Fail > 0 ? UiTheme.Warn : UiTheme.Ok;
            LoadState();

            // 結果の出た場所へ切り替える（失敗があればログ、なければ差分）
            _lowerTabs.SelectedTab = outcome.Fail > 0 ? _logPage : _diffPage;
            Fetched?.Invoke(this, EventArgs.Empty);
        }
        catch (OperationCanceledException)
        {
            Log("中止しました。");
            _step1Result.Text = "中止しました（それまでに取れた分の結果は記録されています）。";
        }
        finally
        {
            _fetch.Enabled = true;
            _cancel.Enabled = false;
            _cts.Dispose();
            _cts = null;
            UpdateApplyState();
        }
    }

    private void ShowDiffs(long runId)
    {
        var diffs = _services.Definitions.GetDiffs(runId);
        _diffs.SuspendLayout();
        _diffs.Rows.Clear();
        foreach (var d in diffs)
        {
            var lang = LanguageCatalog.Find(d.LangCode)?.Name ?? d.LangCode;
            var kind = d.Kind switch { RecordKind.Item => "字句", RecordKind.Version => "版", _ => "機能" };
            var category = d.ChangeType == ChangeType.Moved ? d.OldCategory + " → " + d.Category : d.Category;
            var index = _diffs.Rows.Add(!d.Applied && d.BlockedReason.Length == 0, lang, kind, d.Applied ? d.ChangeType + "（反映済み）" : d.ChangeType,
                category, d.Key, d.OldValue, d.NewValue, d.BlockedReason, d.Id);
            var row = _diffs.Rows[index];
            if (d.Applied || d.BlockedReason.Length > 0)
            {
                row.Cells["on"].Value = false;
                row.Cells["on"].ReadOnly = true;
                row.DefaultCellStyle.ForeColor = d.Applied ? UiTheme.Muted : UiTheme.Warn;
            }
            else
            {
                row.DefaultCellStyle.BackColor = d.ChangeType switch
                {
                    ChangeType.Added => Color.FromArgb(232, 246, 234),
                    ChangeType.Removed => Color.FromArgb(252, 234, 232),
                    _ => Color.FromArgb(255, 248, 225),
                };
            }
        }

        _diffs.ResumeLayout();
        _diffPage.Text = $"差分（{diffs.Count(d => !d.Applied && d.BlockedReason.Length == 0)} 件 未反映）";
        UpdateApplyState();
    }

    private void SetAllChecks(bool on)
    {
        foreach (DataGridViewRow row in _diffs.Rows)
        {
            if (!row.Cells["on"].ReadOnly)
            {
                row.Cells["on"].Value = on;
            }
        }

        UpdateApplyState();
    }

    private List<long> CheckedDiffIds() => _diffs.Rows.Cast<DataGridViewRow>()
        .Where(r => r.Cells["on"].Value is true && !r.Cells["on"].ReadOnly)
        .Select(r => Convert.ToInt64(r.Cells["id"].Value, CultureInfo.InvariantCulture))
        .ToList();

    /// <summary>押せないボタンには、押せない理由を文字で出す。</summary>
    private void UpdateApplyState()
    {
        var count = CheckedDiffIds().Count;
        _apply.Enabled = count > 0 && _cts is null;
        _step2Result.ForeColor = UiTheme.Muted;
        _step2Result.Text = _runId is null ? "まず STEP 1 を実行してください。"
            : _diffs.Rows.Count == 0 ? "差分が無いので、反映は不要です。"
            : count == 0 ? "反映する差分に印を付けてください（反映済み・反映を止めたものは選べません）。"
            : $"{count} 件を反映します。反映すると、字句の色分け・構造図・年表がすぐに新しい定義に変わります。";
    }

    private void Apply()
    {
        var ids = CheckedDiffIds();
        if (ids.Count == 0)
        {
            return;
        }

        var answer = MessageBox.Show($"選んだ {ids.Count} 件の差分を定義に反映します。\n反映した内容は ⑦ 更新履歴に記録されます。よろしいですか？", "定義を反映する",
            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        var applied = _services.Definitions.Apply(ids, Environment.UserName);
        Log($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {applied} 件を反映しました。");
        _services.NotifyDefinitionsChanged();
        if (_runId is { } run)
        {
            ShowDiffs(run);
        }

        _step2Result.ForeColor = UiTheme.Ok;
        _step2Result.Text = $"{applied} 件を反映しました。⑦ 更新履歴で内容を確かめられます。";
    }

    private void Log(string message) => _log.AppendText(message + Environment.NewLine);
}
