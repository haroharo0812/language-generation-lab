using LangGenLab.App.Diagrams;
using LangGenLab.Core.Catalog;
using LangGenLab.Core.Models;

namespace LangGenLab.App.Views;

/// <summary>① 全体図: 12 言語の提供元と実行環境の関係を 1 枚の図で見る。</summary>
internal sealed class FamilyMapView : UserControl
{
    private readonly AppServices _services;
    private readonly FamilyMapDiagram _diagram = new() { Dock = DockStyle.Fill };
    private readonly Dictionary<string, bool> _real = new(StringComparer.Ordinal);

    public FamilyMapView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;
        var header = new Panel { Dock = DockStyle.Top, Height = 54, Padding = new Padding(12, 8, 12, 0) };
        header.Controls.Add(new Label
        {
            Text = "まずは全体像: どの会社・団体が提供する言語で、最後に何の上で動くのか。箱を押すと、その言語の「構造」と「生成の過程」を学べます。",
            Dock = DockStyle.Fill,
            Font = UiTheme.BaseFont,
        });
        header.Controls.Add(new Label { Text = "全体図", Dock = DockStyle.Top, Font = UiTheme.HeadingFont, ForeColor = UiTheme.Accent, Height = 24 });
        Controls.Add(_diagram);
        Controls.Add(header);
        _services.DefinitionsChanged += (_, _) => RefreshMap(null);
    }

    public FamilyMapDiagram Diagram => _diagram;

    public event EventHandler<LanguageInfo>? LanguageClicked
    {
        add => _diagram.LanguageClicked += value;
        remove => _diagram.LanguageClicked -= value;
    }

    public async Task LoadAsync(string? selected)
    {
        foreach (var lang in LanguageCatalog.All)
        {
            _real[lang.Code] = await _services.Generation.GetToolAsync(lang.Code) is not null;
        }

        RefreshMap(selected);
    }

    public void RefreshMap(string? selected)
    {
        _diagram.SetData(LanguageCatalog.All,
            lang => $"{lang.GeneratedForm.Split('（')[0]}\n予約語 {_services.CountOf(lang.Code, SpecCategory.Reserved)}・文脈 {_services.CountOf(lang.Code, SpecCategory.Contextual)}（定義）",
            lang => _real.TryGetValue(lang.Code, out var r) && r,
            selected);
    }

    public void Select(string code) => _diagram.Select(code);
}

/// <summary>② 言語の構造: 5 つの層の図と、DB に入っている字句の定義（公式から取り込んだもの）の一覧。</summary>
internal sealed class StructureView : UserControl
{
    private readonly AppServices _services;
    private readonly StructureDiagram _diagram = new() { Dock = DockStyle.Fill };
    private readonly Label _title = new() { Dock = DockStyle.Top, Height = 26, Font = UiTheme.HeadingFont, ForeColor = UiTheme.Accent };
    private readonly Label _summary = new() { Dock = DockStyle.Top, Height = 44, Font = UiTheme.BaseFont };
    private readonly ComboBox _category = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 160 };
    private readonly TextBox _search = new() { Width = 200, PlaceholderText = "語・説明で絞り込む" };
    private readonly Label _count = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(8, 6, 0, 0) };
    private readonly DataGridView _grid = UiTheme.Grid();
    private List<SpecItem> _items = [];
    private LanguageInfo? _language;

    public StructureView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;
        _category.Items.Add("（すべての区分）");
        _category.Items.AddRange([.. SpecCategory.All]);
        _category.SelectedIndex = 0;

        _grid.Columns.Add(UiTheme.TextColumn("cat", "区分", 110));
        _grid.Columns.Add(UiTheme.TextColumn("term", "語", 150));
        _grid.Columns.Add(UiTheme.TextColumn("summary", "説明（公式ページより）", 300, fill: true));
        _grid.Columns.Add(UiTheme.TextColumn("source", "取得元", 110));
        _grid.Columns.Add(UiTheme.TextColumn("first", "最初に記録", 100));
        _grid.Columns.Add(UiTheme.TextColumn("url", "公式ページ（ダブルクリックで開く）", 260));
        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                UiTheme.OpenUrl(_grid.Rows[e.RowIndex].Cells["url"].Value as string);
            }
        };

        var filter = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, Padding = new Padding(0, 3, 0, 0) };
        filter.Controls.Add(new Label { Text = "字句の定義（DB）", AutoSize = true, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent, Margin = new Padding(0, 6, 8, 0) });
        filter.Controls.Add(_category);
        filter.Controls.Add(_search);
        filter.Controls.Add(_count);
        _category.SelectedIndexChanged += (_, _) => Fill();
        _search.TextChanged += (_, _) => Fill();

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        split.Panel1.Controls.Add(_diagram);
        split.Panel2.Controls.Add(_grid);
        split.Panel2.Controls.Add(filter);

        var head = new Panel { Dock = DockStyle.Top, Height = 74, Padding = new Padding(12, 6, 12, 0) };
        head.Controls.Add(_summary);
        head.Controls.Add(_title);
        Controls.Add(split);
        Controls.Add(head);
        Load += (_, _) => split.SplitterDistance = Math.Max(200, split.Height * 55 / 100);

        _diagram.LayerClicked += (_, layer) =>
        {
            if (layer == "lex")
            {
                _grid.Focus();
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
        _title.Text = $"{language.Name} の構造（{VendorText.Label(language.Vendor)}）";
        _summary.Text = $"{language.Summary}\n提供: {language.Provider}　公式: {language.OfficialHome}";
        _diagram.SetLanguage(language, category => _services.CountOf(language.Code, category));
        _items = _services.Definitions.GetItems(language.Code);
        Fill();
    }

    private void Fill()
    {
        var category = _category.SelectedIndex <= 0 ? null : _category.SelectedItem as string;
        var word = _search.Text.Trim();
        var rows = _items.Where(i => category is null || i.Category == category)
            .Where(i => word.Length == 0 || i.Term.Contains(word, StringComparison.OrdinalIgnoreCase) || i.Summary.Contains(word, StringComparison.OrdinalIgnoreCase))
            .OrderBy(i => Array.IndexOf(SpecCategory.All, i.Category)).ThenBy(i => i.Term, StringComparer.OrdinalIgnoreCase)
            .ToList();
        _grid.SuspendLayout();
        _grid.Rows.Clear();
        foreach (var i in rows)
        {
            _grid.Rows.Add(i.Category, i.Term, i.Summary, i.SourceCode, i.FirstSeenAt.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture), i.DocUrl);
        }

        _grid.ResumeLayout();
        _count.Text = $"{rows.Count} 件（この言語の字句の定義は全部で {_items.Count} 件）";
    }
}

/// <summary>④ 言語の比較: 同じ題目（例: 分岐と繰り返し）を 2 つの言語で並べ、書き方と生成物の違いを見る。</summary>
internal sealed class CompareView : UserControl
{
    private readonly AppServices _services;
    private readonly ComboBox _topic = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 200 };
    private readonly ComboBox _left = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly ComboBox _right = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 150 };
    private readonly Button _generate = UiTheme.PrimaryButton("両方を生成して比べる", 170);
    private readonly Label _status = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(8, 8, 0, 0) };
    private readonly ComparePane _leftPane = new();
    private readonly ComparePane _rightPane = new();
    private readonly DataGridView _grid = UiTheme.Grid();

    public CompareView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;
        foreach (var topic in LessonTopic.All)
        {
            _topic.Items.Add(new TopicItem(topic));
        }

        foreach (var lang in LanguageCatalog.All)
        {
            _left.Items.Add(lang);
            _right.Items.Add(lang);
        }

        _topic.SelectedIndex = 2;
        _left.SelectedItem = LanguageCatalog.Get("csharp");
        _right.SelectedItem = LanguageCatalog.Get("java");

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(8, 5, 8, 0), WrapContents = false };
        bar.Controls.Add(new Label { Text = "題目", AutoSize = true, Font = UiTheme.BoldFont, Margin = new Padding(0, 8, 4, 0) });
        bar.Controls.Add(_topic);
        bar.Controls.Add(new Label { Text = "　左", AutoSize = true, Margin = new Padding(8, 8, 4, 0) });
        bar.Controls.Add(_left);
        bar.Controls.Add(new Label { Text = "右", AutoSize = true, Margin = new Padding(8, 8, 4, 0) });
        bar.Controls.Add(_right);
        bar.Controls.Add(_generate);
        bar.Controls.Add(_status);
        _generate.Margin = new Padding(12, 0, 0, 0);

        var panes = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 6 };
        panes.Panel1.Controls.Add(_leftPane);
        panes.Panel2.Controls.Add(_rightPane);

        _grid.Columns.Add(UiTheme.TextColumn("lang", "言語", 110));
        _grid.Columns.Add(UiTheme.TextColumn("lesson", "この題目のレッスン", 220));
        _grid.Columns.Add(UiTheme.TextColumn("form", "生成されるもの", 300, fill: true));
        _grid.Columns.Add(UiTheme.TextColumn("runtime", "実行環境", 160));
        _grid.Columns.Add(UiTheme.TextColumn("typing", "型の付け方", 260));

        var outer = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        outer.Panel1.Controls.Add(panes);
        outer.Panel2.Controls.Add(_grid);
        outer.Panel2.Controls.Add(new Label { Text = "12 言語の早見表（この題目）", Dock = DockStyle.Top, Height = 22, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent });
        Controls.Add(outer);
        Controls.Add(bar);
        Load += (_, _) =>
        {
            outer.SplitterDistance = Math.Max(250, outer.Height * 64 / 100);
            panes.SplitterDistance = panes.Width / 2;
        };

        _topic.SelectedIndexChanged += async (_, _) => await RefreshAsync();
        _left.SelectedIndexChanged += async (_, _) => await RefreshAsync();
        _right.SelectedIndexChanged += async (_, _) => await RefreshAsync();
        _generate.Click += async (_, _) => await GenerateBothAsync();
    }

    public async Task RefreshAsync()
    {
        if (_topic.SelectedItem is not TopicItem topic || _left.SelectedItem is not LanguageInfo a || _right.SelectedItem is not LanguageInfo b)
        {
            return;
        }

        await _leftPane.ShowAsync(_services, a, topic.Topic);
        await _rightPane.ShowAsync(_services, b, topic.Topic);
        _grid.Rows.Clear();
        foreach (var lang in LanguageCatalog.All)
        {
            var lesson = _services.LessonsOf(lang.Code).FirstOrDefault(l => l.Topic == topic.Topic);
            _grid.Rows.Add(lang.Name, lesson?.Title ?? "", lang.GeneratedForm, lang.RuntimeGroup, lang.Typing);
        }
    }

    private async Task GenerateBothAsync()
    {
        _generate.Enabled = false;
        _status.Text = "生成中…";
        UseWaitCursor = true;
        try
        {
            await _leftPane.GenerateAsync(_services);
            await _rightPane.GenerateAsync(_services);
            _status.Text = "生成しました（結果は DB にキャッシュされ、③ 生成の過程でも使われます）";
        }
        finally
        {
            UseWaitCursor = false;
            _generate.Enabled = true;
        }
    }

    private sealed record TopicItem(string Topic)
    {
        public override string ToString() => LessonTopic.Label(Topic);
    }

    /// <summary>比較の片側: コードと、生成物の先頭（対応のある行）。</summary>
    private sealed class ComparePane : UserControl
    {
        private readonly Label _title = new() { Dock = DockStyle.Top, Height = 24, Font = UiTheme.SubHeadingFont };
        private readonly TextBox _code = UiTheme.ReadOnlyText(code: true);
        private readonly Controls.GeneratedList _generated = new() { Dock = DockStyle.Fill };
        private readonly Label _note = new() { Dock = DockStyle.Top, Height = 34, ForeColor = UiTheme.Muted };
        private LanguageInfo? _language;
        private Lesson? _lesson;

        public ComparePane()
        {
            Dock = DockStyle.Fill;
            var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 5 };
            split.Panel1.Controls.Add(_code);
            split.Panel2.Controls.Add(_generated);
            split.Panel2.Controls.Add(_note);
            Controls.Add(split);
            Controls.Add(_title);
        }

        public async Task ShowAsync(AppServices services, LanguageInfo language, string topic)
        {
            _language = language;
            _lesson = services.LessonsOf(language.Code).FirstOrDefault(l => l.Topic == topic);
            _title.Text = $"{language.Name}　{_lesson?.Title}";
            _title.ForeColor = UiTheme.VendorColor(language.Vendor);
            _code.Text = (_lesson?.Code ?? "").Replace("\n", Environment.NewLine, StringComparison.Ordinal);
            var cached = _lesson is null ? null : await services.Generation.GetCachedAsync(language.Code, _lesson.Code, new Core.Generation.GenerationOptions());
            Show(cached, language);
        }

        public async Task GenerateAsync(AppServices services)
        {
            if (_language is null || _lesson is null)
            {
                return;
            }

            var language = _language;
            var lesson = _lesson;
            var result = await Task.Run(() => services.Generation.GenerateAsync(language.Code, lesson.Code, new Core.Generation.GenerationOptions(), true, CancellationToken.None));
            Show(result, language);
        }

        private void Show(GenerationResult? result, LanguageInfo language)
        {
            var artifact = result?.Artifacts.FirstOrDefault();
            _generated.SetArtifact(artifact);
            _note.Text = result is null
                ? (language.RealKind == RealGenerationKind.ConceptOnly ? "このPCでは図解のみ（［③ 生成の過程］の「図解・公式のコマンド」を参照）。" : "まだ生成していません。上の［両方を生成して比べる］を押してください。")
                : result.IsReal ? $"{artifact?.Title}（{result.ToolName} {result.ToolVersion}）: {artifact?.Lines.Count ?? 0} 行" : result.Note;
        }
    }
}
