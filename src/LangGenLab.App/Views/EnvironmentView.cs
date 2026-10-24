using System.Globalization;
using LangGenLab.Core.Catalog;
using LangGenLab.Core.Environments;

namespace LangGenLab.App.Views;

/// <summary>
/// ⑧ 実行環境。言語ごとの実行環境（.NET SDK・JDK・Python・Node.js・Go・Rust・Ruby・PHP・Oracle Database など）が
/// このPCにあるか、公式の最新版と比べてどうかを一覧にし、無いものは作成、古いものは最新化する（どちらも手動）。
/// 入れる先はこのアプリ専用のフォルダーだけで、PC 全体の設定（PATH・レジストリ）や PC に入っている版は変えない。
/// </summary>
internal sealed class EnvironmentView : UserControl
{
    private readonly AppServices _services;
    private readonly DataGridView _grid = UiTheme.Grid();
    private readonly DataGridView _history = UiTheme.Grid();
    private readonly Button _check = UiTheme.PrimaryButton("STEP 1　公式の最新版を確認する", 240);
    private readonly Button _install = UiTheme.PrimaryButton("STEP 2　印を付けたものを作成・最新化する", 300);
    private readonly Button _markNeeded = UiTheme.SecondaryButton("未導入・更新ありに印", 150);
    private readonly Button _cancel = UiTheme.SecondaryButton("中止", 70);
    private readonly Button _openFolder = UiTheme.SecondaryButton("入れた場所を開く", 130);
    private readonly CheckBox _preview = new() { Text = "プレビュー版（RC・ベータ）も対象にする", AutoSize = true, Margin = new Padding(8, 8, 0, 0) };
    private readonly CheckBox _force = new() { Text = "最新でも入れ直す", AutoSize = true, Margin = new Padding(8, 8, 0, 0) };
    private readonly ProgressBar _progress = new() { Width = 220, Height = 18, Margin = new Padding(8, 7, 0, 0) };
    private readonly Label _step1Result = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(8, 8, 0, 0), MaximumSize = new Size(900, 0) };
    private readonly Label _step2Result = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(8, 8, 0, 0), MaximumSize = new Size(900, 0) };
    private readonly TextBox _log = UiTheme.ReadOnlyText();
    private readonly TabControl _lowerTabs = new() { Dock = DockStyle.Fill };
    private readonly TabPage _logPage = new("ログ");
    private readonly TabPage _historyPage = new("作成・最新化の履歴（DB）");
    private List<RuntimeStatus> _statuses = [];
    private CancellationTokenSource? _cts;
    private bool _loaded;

    public EnvironmentView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;

        _grid.ReadOnly = false;
        _grid.Columns.Add(new DataGridViewCheckBoxColumn { Name = "on", HeaderText = "対象", Width = 44 });
        _grid.Columns.Add(UiTheme.TextColumn("title", "実行環境", 220));
        _grid.Columns.Add(UiTheme.TextColumn("langs", "使う言語", 120));
        _grid.Columns.Add(UiTheme.TextColumn("inuse", "アプリが使う版", 150));
        _grid.Columns.Add(UiTheme.TextColumn("pc", "PC に入っている版", 130));
        _grid.Columns.Add(UiTheme.TextColumn("managed", "アプリ専用の版", 120));
        _grid.Columns.Add(UiTheme.TextColumn("latest", "公式の最新版", 130));
        _grid.Columns.Add(UiTheme.TextColumn("state", "状態", 170));
        _grid.Columns.Add(UiTheme.TextColumn("size", "大きさの目安", 260, fill: true));
        _grid.Columns.Add(UiTheme.TextColumn("provider", "配布元（ダブルクリックで開く）", 240));
        _grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "key", Visible = false });
        foreach (DataGridViewColumn column in _grid.Columns)
        {
            column.ReadOnly = column.Name != "on";
        }

        _history.Columns.Add(UiTheme.TextColumn("at", "日時", 130));
        _history.Columns.Add(UiTheme.TextColumn("title", "実行環境", 200));
        _history.Columns.Add(UiTheme.TextColumn("action", "操作", 60));
        _history.Columns.Add(UiTheme.TextColumn("change", "版の変化", 200));
        _history.Columns.Add(UiTheme.TextColumn("result", "結果", 60));
        _history.Columns.Add(UiTheme.TextColumn("hash", "照合したハッシュ", 160));
        _history.Columns.Add(UiTheme.TextColumn("url", "取得元", 300, fill: true));
        _history.Columns.Add(UiTheme.TextColumn("by", "実行者", 140));
        _history.Columns.Add(new DataGridViewTextBoxColumn { Name = "message", Visible = false });

        var intro = new Label
        {
            Dock = DockStyle.Top,
            Height = 46,
            Padding = new Padding(12, 4, 12, 0),
            Text = "本物の生成に使う、言語ごとの実行環境です。このPCに無いものは「作成」、古いものは「最新化」できます。どちらも各言語の公式の配布元から取り、公開されているハッシュ（SHA-256 など）と照合してから、" +
                   "このアプリ専用のフォルダーに入れます。PC 全体の設定（PATH）や、PC にすでに入っている版は変えません（アプリ専用の版があれば、そちらを優先して使います）。",
        };

        var step1 = new GroupBox { Text = "STEP 1　確かめる（公式の配布元に最新版を問い合わせる。まだ何も入れない）", Dock = DockStyle.Top, Height = 74, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent };
        var step1Flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, Font = UiTheme.BaseFont, ForeColor = Color.Black };
        step1Flow.Controls.AddRange([_check, _preview, _progress, _step1Result]);
        step1.Controls.Add(step1Flow);

        var step2 = new GroupBox { Text = "STEP 2　作成・最新化する（印を付けたものだけ）", Dock = DockStyle.Top, Height = 74, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent };
        var step2Flow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = true, Font = UiTheme.BaseFont, ForeColor = Color.Black };
        step2Flow.Controls.AddRange([_markNeeded, _install, _cancel, _force, _openFolder, _step2Result]);
        step2.Controls.Add(step2Flow);
        _cancel.Enabled = false;
        _markNeeded.Margin = new Padding(0, 0, 8, 0);
        _install.Margin = new Padding(0, 0, 6, 0);
        _openFolder.Margin = new Padding(8, 0, 0, 0);

        _logPage.Controls.Add(_log);
        _historyPage.Controls.Add(_history);
        _lowerTabs.TabPages.AddRange([_logPage, _historyPage]);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_grid);
        split.Panel1.Controls.Add(new Label { Text = "実行環境（言語ごと）", Dock = DockStyle.Top, Height = 22, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent, Padding = new Padding(2, 4, 0, 0) });
        split.Panel2.Controls.Add(_lowerTabs);
        split.Panel2.Controls.Add(step2);
        Controls.Add(split);
        Controls.Add(step1);
        Controls.Add(intro);
        // 一覧の 11 行が隠れずに見える高さにする
        Load += (_, _) => split.SplitterDistance = Math.Max(330, split.Height * 56 / 100);

        _check.Click += async (_, _) => await RefreshAsync(checkLatest: true);
        _preview.CheckedChanged += async (_, _) =>
        {
            if (_statuses.Any(s => s.Latest is not null))
            {
                await RefreshAsync(checkLatest: true);
            }
        };
        _install.Click += async (_, _) => await InstallAsync();
        _markNeeded.Click += (_, _) => MarkNeeded();
        _cancel.Click += (_, _) => _cts?.Cancel();
        _openFolder.Click += (_, _) => OpenFolder();
        _grid.CurrentCellDirtyStateChanged += (_, _) =>
        {
            if (_grid.IsCurrentCellDirty)
            {
                _grid.CommitEdit(DataGridViewDataErrorContexts.Commit);
            }
        };
        _grid.CellValueChanged += (_, _) => UpdateInstallState();
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && e.ColumnIndex > 0 && _statuses.FirstOrDefault(s => s.Definition.Key == _grid.Rows[e.RowIndex].Cells["key"].Value as string) is { } status)
            {
                UiTheme.OpenUrl(status.Latest?.SourceUrl is { Length: > 0 } url && e.ColumnIndex == _grid.Columns["latest"]!.Index ? url : status.Definition.HomeUrl);
            }
        };
        _history.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                _lowerTabs.SelectedTab = _logPage;
                _log.Text = (_history.Rows[e.RowIndex].Cells["message"].Value as string ?? "").Replace("\n", Environment.NewLine, StringComparison.Ordinal);
            }
        };
    }

    /// <summary>作成・最新化が終わった（生成の画面と左の一覧の「本物で生成」を作り直すため）。</summary>
    public event EventHandler? EnvironmentsChanged;

    public DataGridView Grid => _grid;

    public Button CheckButton => _check;

    /// <summary>タブを開いたとき。初回だけ、PC の状態を読み込む（公式への問い合わせは STEP 1 を押したときだけ）。</summary>
    public async Task LoadStateAsync()
    {
        LoadHistory();
        if (!_loaded)
        {
            _loaded = true;
            await RefreshAsync(checkLatest: false);
        }
    }

    /// <summary>［③ 生成の過程］の［⑧ 実行環境を作成…］から来たとき: その言語の実行環境に印を付ける。</summary>
    public async Task FocusLanguageAsync(string langCode)
    {
        await LoadStateAsync();
        var forLanguage = _statuses.Where(s => s.Definition.Languages.Contains(langCode, StringComparer.Ordinal)).ToList();
        var needed = forLanguage.Where(s => !s.IsInstalled || s.CanUpdate).Select(s => s.Definition.Key).ToHashSet(StringComparer.Ordinal);
        if (needed.Count == 0)
        {
            needed = forLanguage.Select(s => s.Definition.Key).ToHashSet(StringComparer.Ordinal);
        }

        foreach (DataGridViewRow row in _grid.Rows)
        {
            var target = needed.Contains(row.Cells["key"].Value as string ?? "");
            row.Cells["on"].Value = target;
            if (target)
            {
                _grid.CurrentCell = row.Cells["title"];
            }
        }

        var name = LanguageCatalog.Find(langCode)?.Name ?? langCode;
        _step2Result.ForeColor = UiTheme.Accent;
        _step2Result.Text = $"{name} の実行環境に印を付けました。STEP 1 で最新版を確かめてから、STEP 2 を押してください。";
        UpdateInstallState();
    }

    private async Task RefreshAsync(bool checkLatest)
    {
        if (_cts is not null)
        {
            return;
        }

        var marked = MarkedKeys();
        _cts = new CancellationTokenSource();
        SetBusy(true);
        _progress.Style = ProgressBarStyle.Continuous;
        _progress.Value = 0;
        var progress = new Progress<RuntimeProgress>(p =>
        {
            _step1Result.ForeColor = UiTheme.Muted;
            _step1Result.Text = p.Message;
            if (p.Fraction is { } f)
            {
                _progress.Value = (int)Math.Clamp(f * 100, 0, 100);
            }
        });
        try
        {
            var preview = _preview.Checked;
            _statuses = await Task.Run(() => _services.Environments.GetStatusesAsync(checkLatest, preview, progress, _cts.Token));
            Fill(marked);
            var updates = _statuses.Count(s => s.CanUpdate);
            var missing = _statuses.Count(s => !s.IsInstalled);
            var failed = _statuses.Count(s => s.LatestError.Length > 0);
            _step1Result.ForeColor = failed > 0 ? UiTheme.Caution : UiTheme.Ok;
            _step1Result.Text = checkLatest
                ? $"確認しました: 未導入 {missing}・更新あり {updates}・最新 {_statuses.Count(s => s.IsInstalled && s.Latest is not null && !s.CanUpdate)}" + (failed > 0 ? $"・確認できなかったもの {failed}（ネットワークを確かめてください）" : "") +
                  $"（{DateTime.Now:HH:mm} 時点）"
                : $"このPCの状態を読み込みました（未導入 {missing}）。公式の最新版と比べるには STEP 1 を押してください。";
            if (checkLatest)
            {
                foreach (var s in _statuses)
                {
                    Log($"{s.Definition.Title}: " + (s.Latest is { } l ? $"公式の最新版 {l.Version}{(l.IsPreview ? "（プレビュー）" : "")}（{l.SourceUrl}）" : "確認できませんでした " + s.LatestError));
                }
            }
        }
        catch (OperationCanceledException)
        {
            _step1Result.Text = "中止しました。";
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
        }
    }

    private void Fill(HashSet<string> marked)
    {
        _grid.SuspendLayout();
        _grid.Rows.Clear();
        foreach (var s in _statuses)
        {
            var d = s.Definition;
            var langs = string.Join("・", d.Languages.Select(c => LanguageCatalog.Find(c)?.Name ?? c));
            var inUse = s.InUseVersion is { } v ? $"{v}（{s.InUseOrigin}）" : "－";
            var pc = s.SystemVersion ?? (d.Key == "oracle" ? "－（Docker で動かす）" : "－");
            var managed = s.Managed?.Version ?? "－";
            var latest = s.Latest is { } l ? l.Version + (l.IsPreview ? "（プレビュー）" : "") : s.LatestError.Length > 0 ? "確認できず" : "未確認";
            var size = d.SizeNote + (d.Requires is { } r ? $"。先に {EnvironmentManager.Find(r).Title} が必要" : "");
            var index = _grid.Rows.Add(marked.Contains(d.Key), d.Title, langs, inUse, pc, managed, latest, s.StateText, size, d.Provider, d.Key);
            var row = _grid.Rows[index];
            row.Cells["state"].Style.ForeColor = !s.IsInstalled ? UiTheme.Caution : s.CanUpdate ? UiTheme.Warn : s.Latest is not null ? UiTheme.Ok : UiTheme.Muted;
            row.DefaultCellStyle.BackColor = !s.IsInstalled ? Color.FromArgb(255, 248, 225) : s.CanUpdate ? Color.FromArgb(252, 234, 232) : Color.White;
            row.Cells["inuse"].ToolTipText = s.Managed?.Root ?? s.SystemPath ?? "";
            row.Cells["pc"].ToolTipText = s.SystemPath ?? "";
            if (s.LatestError.Length > 0)
            {
                row.Cells["latest"].ToolTipText = s.LatestError;
            }
        }

        _grid.ResumeLayout();
        UpdateInstallState();
    }

    private HashSet<string> MarkedKeys() => _grid.Rows.Cast<DataGridViewRow>()
        .Where(r => r.Cells["on"].Value is true)
        .Select(r => r.Cells["key"].Value as string ?? "")
        .ToHashSet(StringComparer.Ordinal);

    private void MarkNeeded()
    {
        foreach (DataGridViewRow row in _grid.Rows)
        {
            var status = _statuses.FirstOrDefault(s => s.Definition.Key == row.Cells["key"].Value as string);

            // Oracle は約 900 MB と大きいので、まとめての印には含めない（必要なときに個別に印を付ける）
            row.Cells["on"].Value = status is not null && status.Definition.Key != "oracle" && (!status.IsInstalled || status.CanUpdate);
        }

        UpdateInstallState();
    }

    private void UpdateInstallState()
    {
        var count = MarkedKeys().Count;
        _install.Enabled = count > 0 && _cts is null;
        if (_cts is not null)
        {
            return;
        }

        if (_statuses.Count > 0 && !_statuses.Any(s => s.Latest is not null) && count == 0)
        {
            _step2Result.ForeColor = UiTheme.Muted;
            _step2Result.Text = "STEP 1 で公式の最新版を確かめると、更新があるものが分かります。";
        }
        else if (count == 0)
        {
            _step2Result.ForeColor = UiTheme.Muted;
            _step2Result.Text = "作成・最新化するものに印を付けてください（［未導入・更新ありに印］で、まとめて付けられます）。";
        }
    }

    private async Task InstallAsync()
    {
        var targets = EnvironmentManager.All.Where(d => MarkedKeys().Contains(d.Key)).ToList();
        if (targets.Count == 0)
        {
            return;
        }

        var lines = targets.Select(d =>
        {
            var s = _statuses.First(x => x.Definition.Key == d.Key);
            var action = s.IsInstalled ? "最新化" : "作成";
            return $"・{d.Title}（{action}{(s.Latest is { } l ? " → " + l.Version : "")}）: {d.SizeNote}";
        });
        var docker = targets.Any(d => d.Key == "oracle") ? "\n\nOracle AI Database Free は Docker Desktop で動かします。Docker のエンジンが止まっていれば Docker Desktop を起動します。" : "";
        var answer = MessageBox.Show(
            "次の実行環境を、公式の配布元から取得して、このアプリ専用のフォルダーに入れます。\n\n" + string.Join("\n", lines) +
            $"\n\n入れる場所: {_services.Tools.ToolsRoot}（Ruby は %LOCALAPPDATA%\\Programs\\LangGenLab-runtimes）{docker}\n\nPC 全体の設定（PATH）や、PC にすでに入っている版は変えません。よろしいですか？",
            "実行環境を作成・最新化する", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        _cts = new CancellationTokenSource();
        SetBusy(true);
        _lowerTabs.SelectedTab = _logPage;
        var progress = new Progress<RuntimeProgress>(p =>
        {
            _step2Result.ForeColor = UiTheme.Muted;
            _step2Result.Text = p.Message;
            if (p.Fraction is { } f)
            {
                _progress.Style = ProgressBarStyle.Continuous;
                _progress.Value = (int)Math.Clamp(f * 100, 0, 100);
            }
            else if (!p.Transient)
            {
                _progress.Style = ProgressBarStyle.Marquee;
            }

            if (!p.Transient)
            {
                Log(p.Message);
            }
        });
        var ok = 0;
        var failed = 0;
        try
        {
            var preview = _preview.Checked;
            var force = _force.Checked;
            foreach (var target in targets)
            {
                Log($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} ── {target.Title} ──");
                try
                {
                    var outcome = await Task.Run(() => _services.Environments.InstallAsync(target, preview, force, progress, _cts.Token, Environment.UserName));
                    ok++;
                    Log(outcome.Message);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    failed++;
                    Log($"失敗しました: {ex.Message}（それまで使っていた版はそのまま使えます）");
                }
            }

            _step2Result.ForeColor = failed > 0 ? UiTheme.Warn : UiTheme.Ok;
            _step2Result.Text = $"終わりました: 成功 {ok}・失敗 {failed}。" + (ok > 0 ? "［③ 生成の過程］で、本物の生成物を見られます。" : "");
        }
        catch (OperationCanceledException)
        {
            Log("中止しました（途中まで取得したファイルは使いません。それまで使っていた版はそのまま使えます）。");
            _step2Result.Text = "中止しました。";
        }
        finally
        {
            _cts.Dispose();
            _cts = null;
            SetBusy(false);
            _progress.Style = ProgressBarStyle.Continuous;
            _progress.Value = 0;
        }

        LoadHistory();
        _statuses = await Task.Run(() => _services.Environments.GetStatusesAsync(false, _preview.Checked, null, CancellationToken.None));
        Fill([]);
        _services.NotifyEnvironmentsChanged();
        EnvironmentsChanged?.Invoke(this, EventArgs.Empty);
    }

    private void LoadHistory()
    {
        _history.SuspendLayout();
        _history.Rows.Clear();
        foreach (var h in _services.EnvironmentHistory.GetHistory())
        {
            var change = h.OldVersion.Length > 0 && h.OldVersion != h.NewVersion ? $"{h.OldVersion} → {h.NewVersion}" : h.NewVersion;
            var index = _history.Rows.Add(h.StartedAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture), h.RuntimeTitle, h.Action, change + (h.IsPreview ? "（プレビュー）" : ""),
                h.Result, h.HashText.Length > 24 ? h.HashText[..24] + "…" : h.HashText, h.DownloadUrl, h.RunBy, h.Message);
            _history.Rows[index].Cells["result"].Style.ForeColor = h.Result == "成功" ? UiTheme.Ok : h.Result == "失敗" ? UiTheme.Warn : UiTheme.Caution;
        }

        _history.ResumeLayout();
        _historyPage.Text = $"作成・最新化の履歴（DB・{_history.Rows.Count} 件。ダブルクリックでログ）";
    }

    private void SetBusy(bool busy)
    {
        _check.Enabled = !busy;
        _install.Enabled = !busy && MarkedKeys().Count > 0;
        _markNeeded.Enabled = !busy;
        _preview.Enabled = !busy;
        _cancel.Enabled = busy;
        _grid.Enabled = !busy;
        UseWaitCursor = busy;
    }

    private void OpenFolder()
    {
        var dir = _services.Tools.ToolsRoot;
        Directory.CreateDirectory(dir);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", "\"" + dir + "\"") { UseShellExecute = true });
    }

    private void Log(string message) => _log.AppendText(message + Environment.NewLine);

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts?.Cancel();
            _cts?.Dispose();
        }

        base.Dispose(disposing);
    }
}
