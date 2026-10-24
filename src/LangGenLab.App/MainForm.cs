using System.Globalization;
using LangGenLab.App.Views;
using LangGenLab.Core.Catalog;
using LangGenLab.Core.Models;
using TreeNode = System.Windows.Forms.TreeNode;

namespace LangGenLab.App;

/// <summary>
/// メイン画面。上端に「いまの定義の状態」の帯（いつ公式から取得し、いつ反映したか）、左に言語の一覧、中央に 7 つのタブ。
/// </summary>
internal sealed class MainForm : Form
{
    private readonly AppServices _services;
    private readonly Label _definitionText = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Font = UiTheme.BaseFont, Padding = new Padding(10, 0, 0, 0) };
    private readonly Button _updateButton = UiTheme.PrimaryButton("⑥ 定義を更新する（公式から取得）", 250);
    private readonly Button _toolsButton = UiTheme.SecondaryButton("このPCのツール", 120);
    private readonly TreeView _languages = new() { Dock = DockStyle.Fill, Font = UiTheme.BaseFont, HideSelection = false, FullRowSelect = true, ItemHeight = 26, ShowLines = false };
    private readonly Label _languageInfo = new() { Dock = DockStyle.Bottom, Height = 132, Padding = new Padding(8, 6, 6, 6), Font = UiTheme.SmallFont, ForeColor = UiTheme.Muted, BackColor = UiTheme.Canvas };
    private readonly TabControl _tabs = new() { Dock = DockStyle.Fill, Font = UiTheme.BaseFont, Padding = new Point(14, 5) };
    private readonly ToolStripStatusLabel _statusText = new() { Spring = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly ToolStripStatusLabel _dbText = new();
    private readonly Dictionary<string, bool> _real = new(StringComparer.Ordinal);
    private LanguageInfo _current = LanguageCatalog.Get("csharp");

    public MainForm(AppServices services, string startupMessage)
    {
        _services = services;
        Text = "コード生成ラボ ― 言語の構造から、プログラムが生成されるまで";
        Size = new Size(1400, 880);
        MinimumSize = new Size(1024, 680);
        StartPosition = FormStartPosition.CenterScreen;
        Font = UiTheme.BaseFont;
        UiTheme.ApplyAppIcon(this);

        FamilyMap = new FamilyMapView(services);
        Structure = new StructureView(services);
        Generation = new GenerationView(services);
        Compare = new CompareView(services);
        Versions = new VersionsView(services);
        DefinitionUpdate = new UpdateView(services);
        History = new ChangeHistoryView(services);

        BuildLayout();
        _statusText.Text = startupMessage.Length > 0 ? startupMessage : "準備ができました。左の言語を選び、③ 生成の過程 でレッスンを開いてください。";
        _dbText.Text = $"DB: {services.Db.ServerName} / {services.Db.DatabaseName}";

        FamilyMap.LanguageClicked += async (_, lang) =>
        {
            SelectLanguage(lang.Code);
            _tabs.SelectedIndex = 2;
            await LoadTabAsync();
        };
        _languages.AfterSelect += async (_, e) =>
        {
            if (e.Node?.Tag is LanguageInfo lang && lang.Code != _current.Code)
            {
                _current = lang;
                ShowLanguageInfo();
                await LoadTabAsync();
            }
        };
        _tabs.SelectedIndexChanged += async (_, _) => await LoadTabAsync();
        _updateButton.Click += (_, _) => _tabs.SelectedTab = _tabs.TabPages[5];
        _toolsButton.Click += async (_, _) => await ShowToolsAsync();
        services.DefinitionsChanged += (_, _) => RefreshDefinitionBar();
        DefinitionUpdate.Fetched += (_, _) => RefreshDefinitionBar();
        Shown += async (_, _) =>
        {
            RefreshDefinitionBar();
            await LoadToolBadgesAsync();
            await LoadTabAsync();
        };
    }

    public FamilyMapView FamilyMap { get; }
    public StructureView Structure { get; }
    public GenerationView Generation { get; }
    public CompareView Compare { get; }
    public VersionsView Versions { get; }
    public UpdateView DefinitionUpdate { get; }
    public ChangeHistoryView History { get; }
    public TabControl Tabs => _tabs;

    private void BuildLayout()
    {
        var bar = new Panel { Dock = DockStyle.Top, Height = 46, BackColor = UiTheme.AccentLight };
        var buttons = new FlowLayoutPanel { Dock = DockStyle.Right, Width = 400, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(0, 7, 8, 0), WrapContents = false };
        buttons.Controls.Add(_updateButton);
        buttons.Controls.Add(_toolsButton);
        _toolsButton.Margin = new Padding(0, 0, 8, 0);
        bar.Controls.Add(_definitionText);
        bar.Controls.Add(buttons);

        var left = new Panel { Dock = DockStyle.Left, Width = 210, BackColor = UiTheme.Surface };
        left.Controls.Add(_languages);
        left.Controls.Add(_languageInfo);
        left.Controls.Add(new Label { Text = "言語を選ぶ", Dock = DockStyle.Top, Height = 28, Font = UiTheme.SubHeadingFont, ForeColor = UiTheme.Accent, Padding = new Padding(8, 6, 0, 0) });
        FillLanguageTree();

        AddTab("① 全体図", FamilyMap);
        AddTab("② 言語の構造", Structure);
        AddTab("③ 生成の過程", Generation);
        AddTab("④ 言語の比較", Compare);
        AddTab("⑤ 版の歴史", Versions);
        AddTab("⑥ 定義の更新", DefinitionUpdate);
        AddTab("⑦ 更新履歴", History);

        var status = new StatusStrip();
        status.Items.Add(_statusText);
        status.Items.Add(_dbText);

        Controls.Add(_tabs);
        Controls.Add(new Splitter { Dock = DockStyle.Left, Width = 4, BackColor = UiTheme.Border });
        Controls.Add(left);
        Controls.Add(bar);
        Controls.Add(status);

        // ドッキングは追加の逆順で外側から決まる。Fill のタブを最後に配置させるため、先頭（索引 0）にする
        Controls.SetChildIndex(_tabs, 0);
    }

    private void AddTab(string title, Control view)
    {
        var page = new TabPage(title) { BackColor = UiTheme.Surface };
        page.Controls.Add(view);
        _tabs.TabPages.Add(page);
    }

    private void FillLanguageTree()
    {
        _languages.BeginUpdate();
        _languages.Nodes.Clear();
        foreach (var vendor in new[] { Vendor.Microsoft, Vendor.Oracle, Vendor.Oss })
        {
            var vendorNode = new TreeNode(VendorText.Label(vendor)) { ForeColor = UiTheme.VendorColor(vendor), NodeFont = UiTheme.BoldFont };
            foreach (var lang in LanguageCatalog.All.Where(l => l.Vendor == vendor))
            {
                var label = lang.Name + (_real.TryGetValue(lang.Code, out var real) ? (real ? "　● 本物で生成" : "　○ 図解") : "");
                vendorNode.Nodes.Add(new TreeNode(label) { Tag = lang, Name = lang.Code });
            }

            _languages.Nodes.Add(vendorNode);
        }

        _languages.ExpandAll();
        _languages.EndUpdate();
        SelectLanguage(_current.Code);
    }

    public void SelectLanguage(string code)
    {
        var node = _languages.Nodes.Find(code, searchAllChildren: true).FirstOrDefault();
        if (node is not null && _languages.SelectedNode != node)
        {
            _languages.SelectedNode = node;
        }

        _current = LanguageCatalog.Get(code);
        ShowLanguageInfo();
    }

    public LanguageInfo CurrentLanguage => _current;

    private void ShowLanguageInfo()
    {
        var lang = _current;
        _languageInfo.Text = $"{lang.Name}（{VendorText.Label(lang.Vendor)}）\n生成されるもの: {lang.GeneratedForm}\n実行: {lang.RuntimeGroup}\n" +
            (_real.TryGetValue(lang.Code, out var real) && real ? "このPCで本物を生成できます。" : lang.RealToolLabel);
        FamilyMap.Select(lang.Code);
    }

    private async Task LoadToolBadgesAsync()
    {
        foreach (var lang in LanguageCatalog.All)
        {
            _real[lang.Code] = await _services.Generation.GetToolAsync(lang.Code) is not null;
        }

        FillLanguageTree();
    }

    public async Task LoadTabAsync()
    {
        DefinitionUpdate.CurrentLanguage = _current.Code;
        switch (_tabs.SelectedIndex)
        {
            case 0:
                await FamilyMap.LoadAsync(_current.Code);
                break;
            case 1:
                Structure.SetLanguage(_current);
                break;
            case 2:
                await Generation.SetLanguageAsync(_current);
                break;
            case 3:
                await Compare.RefreshAsync();
                break;
            case 4:
                Versions.SetLanguage(_current);
                break;
            case 5:
                DefinitionUpdate.LoadState();
                break;
            case 6:
                History.LoadState();
                break;
        }
    }

    /// <summary>上端の帯: 定義がいつ取得・反映されたかを、どの画面からも見えるようにする。</summary>
    public void RefreshDefinitionBar()
    {
        var s = _services.Definitions.GetSummary();
        var fetched = s.LastFetchedAt is { } f ? f.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "まだ取得していない";
        var applied = s.LastAppliedAt is { } a ? a.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "－";
        var text = $"いまの定義: {s.LanguageCount} 言語・字句 {s.ItemCount:N0}・版 {s.VersionCount:N0}・機能 {s.FeatureCount:N0} 件　｜　公式から最終取得 {fetched}　｜　最終反映 {applied}";
        if (s.PendingDiffCount > 0)
        {
            text += $"　｜　未反映の差分 {s.PendingDiffCount} 件";
        }

        if (s.LastRunFailCount > 0)
        {
            text += $"　｜　前回の取得で失敗 {s.LastRunFailCount} か所";
        }

        var days = s.LastFetchedAt is { } last ? (DateTime.Now - last).TotalDays : double.MaxValue;
        if (days > 30)
        {
            text += s.LastFetchedAt is null ? "　｜　同梱の定義を使用中" : $"　｜　前回の取得から {(int)days} 日たっています";
        }

        _definitionText.Text = text;
        _definitionText.ForeColor = s.PendingDiffCount > 0 || s.LastRunFailCount > 0 || (days > 30 && s.LastFetchedAt is not null) ? UiTheme.Caution : Color.FromArgb(30, 40, 60);
    }

    private async Task ShowToolsAsync()
    {
        var names = new[] { "dotnet", "fsc", "javac", "javap", "java", "python", "pwsh", "node", "npm", "tsc", "go", "rustc", "ruby", "php" };
        var lines = new List<string> { "このPCで見つかった公式ツール（本物の生成に使います。見つからない言語は図解で学びます）", "" };
        UseWaitCursor = true;
        foreach (var name in names)
        {
            var info = await _services.Tools.GetAsync(name);
            lines.Add(info.Found ? $"● {name,-7} {info.Version,-18} {info.Path}" : $"○ {name,-7} {info.Note}");
        }

        UseWaitCursor = false;
        lines.Add("");
        lines.Add("C# と Visual Basic のコンパイラー（Roslyn " + Core.Generation.RoslynGenerator.CompilerVersion + "）はアプリに同梱しています。");
        lines.Add("作業フォルダー: " + _services.Tools.DataDirectory);
        using var dialog = new Form { Text = "このPCのツール", Size = new Size(860, 480), StartPosition = FormStartPosition.CenterParent, Font = UiTheme.BaseFont, MinimizeBox = false, MaximizeBox = false };
        var text = UiTheme.ReadOnlyText(code: true);
        text.Text = string.Join(Environment.NewLine, lines);
        dialog.Controls.Add(text);
        dialog.ShowDialog(this);
    }

    public void SetStatus(string text) => _statusText.Text = text;
}
