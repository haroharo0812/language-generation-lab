using LangGenLab.App.Controls;
using LangGenLab.App.Diagrams;
using LangGenLab.Core.Generation;
using LangGenLab.Core.Lexing;
using LangGenLab.Core.Models;

namespace LangGenLab.App.Views;

/// <summary>
/// ③ 生成の過程: レッスンのコード（書き方）と、そこから生成されるもの（トークン・構文木・型・IL・実行結果）を並べて見る画面。
/// コードの行を選ぶと、その行から作られたものが、字句・構文木・生成物・対応図のすべてで光る。
/// </summary>
internal sealed class GenerationView : UserControl
{
    private readonly AppServices _services;
    private readonly Dictionary<string, (string Tool, string Version)?> _toolStatus = new(StringComparer.Ordinal);

    private readonly ComboBox _lessonBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 360, Font = UiTheme.BaseFont };
    private readonly Button _generate = UiTheme.PrimaryButton("生成する ▶", 130);
    private readonly Button _reset = UiTheme.SecondaryButton("元のコードに戻す", 130);
    private readonly Button _installTs = UiTheme.SecondaryButton("TypeScript を導入", 140);
    private readonly CheckBox _optimize = new() { Text = "最適化あり", AutoSize = true, Margin = new Padding(8, 8, 0, 0) };
    private readonly CheckBox _run = new() { Text = "作ったプログラムを実行", AutoSize = true, Checked = true, Margin = new Padding(8, 8, 0, 0) };
    private readonly Label _status = new() { Dock = DockStyle.Top, Height = 22, ForeColor = UiTheme.Muted, Padding = new Padding(10, 3, 0, 0) };
    private readonly PipelineDiagram _pipeline = new() { Dock = DockStyle.Top };
    private readonly Label _stageDetail = new()
    {
        Dock = DockStyle.Top,
        Height = 40,
        Padding = new Padding(10, 4, 10, 2),
        ForeColor = Color.FromArgb(40, 40, 40),
        BackColor = UiTheme.Canvas,
        Text = "上の図は、この言語のソースがプログラムになるまでの段です。段を押すと、その段で作られたもの（トークン・構文木・IL など）を右に表示し、ここに段の説明を出します。",
    };

    private readonly CodeEditor _editor = new() { Dock = DockStyle.Fill };
    private readonly ListBox _notes = new() { Dock = DockStyle.Fill, Font = UiTheme.BaseFont, IntegralHeight = false, HorizontalScrollbar = true };
    private readonly TextBox _points = UiTheme.ReadOnlyText();
    private readonly Label _watch = new() { Dock = DockStyle.Top, AutoSize = false, Height = 58, Padding = new Padding(8, 6, 8, 4), BackColor = Color.FromArgb(255, 250, 230), ForeColor = Color.FromArgb(90, 60, 0) };

    private readonly TabControl _right = new() { Dock = DockStyle.Fill };
    private readonly TabPage _tokensPage = new("字句（トークン）");
    private readonly TabPage _treePage = new("構文木");
    private readonly TabPage _semanticPage = new("意味解析");
    private readonly TabPage _generatedPage = new("生成物");
    private readonly TabPage _mapPage = new("対応図");
    private readonly TabPage _runPage = new("実行結果");
    private readonly TabPage _conceptPage = new("図解・公式のコマンド");

    private readonly RadioButton _tokensGeneric = new() { Text = "定義に基づく字句（本アプリ・DB の定義を使用）", AutoSize = true, Checked = true };
    private readonly RadioButton _tokensCompiler = new() { Text = "コンパイラー本物の字句", AutoSize = true, Enabled = false };
    private readonly Label _tokenSource = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(10, 6, 0, 0) };
    private readonly TokenStripDiagram _tokens = new() { Dock = DockStyle.Fill };
    private readonly Label _treeSource = new() { AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(4, 6, 0, 0) };
    private readonly CheckBox _hideTokens = new() { Text = "トークン（葉）を隠す", AutoSize = true, Checked = true, Margin = new Padding(12, 4, 0, 0) };
    private readonly TreeDiagram _tree = new() { Dock = DockStyle.Fill };
    private readonly ListView _diagnostics = new() { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, Font = UiTheme.BaseFont };
    private readonly ListBox _facts = new() { Dock = DockStyle.Fill, Font = UiTheme.BaseFont, IntegralHeight = false, HorizontalScrollbar = true };
    private readonly ComboBox _artifactBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly Label _artifactDescription = new() { Dock = DockStyle.Top, Height = 40, Padding = new Padding(6, 2, 6, 2), ForeColor = UiTheme.Muted };
    private readonly GeneratedList _generated = new() { Dock = DockStyle.Fill };
    private readonly ComboBox _mapArtifactBox = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 300 };
    private readonly CorrespondenceDiagram _map = new() { Dock = DockStyle.Fill };
    private readonly TextBox _runOutput = UiTheme.ReadOnlyText(code: true);
    private readonly TextBox _concept = CreateConceptBox();

    private static TextBox CreateConceptBox()
    {
        var box = UiTheme.ReadOnlyText(code: true);
        box.WordWrap = true;
        box.ScrollBars = ScrollBars.Vertical;
        return box;
    }

    private readonly System.Windows.Forms.Timer _retokenize = new() { Interval = 700 };
    private LanguageInfo? _language;
    private Lesson? _lesson;
    private GenerationResult? _result;
    private List<Token> _genericTokens = [];
    private CancellationTokenSource? _cts;
    private bool _syncingNotes;

    public GenerationView(AppServices services)
    {
        _services = services;
        Dock = DockStyle.Fill;
        BuildLayout();
        WireEvents();
    }

    public LanguageInfo? Language => _language;

    public Lesson? CurrentLesson => _lesson;

    public TabControl RightTabs => _right;

    public Button GenerateButton => _generate;

    public ComboBox LessonBox => _lessonBox;

    private void BuildLayout()
    {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 40, Padding = new Padding(6, 5, 6, 0), WrapContents = false };
        bar.Controls.Add(new Label { Text = "レッスン", AutoSize = true, Margin = new Padding(0, 8, 4, 0), Font = UiTheme.BoldFont });
        bar.Controls.Add(_lessonBox);
        bar.Controls.Add(_generate);
        bar.Controls.Add(_reset);
        bar.Controls.Add(_optimize);
        bar.Controls.Add(_run);
        bar.Controls.Add(_installTs);
        _installTs.Visible = false;
        _lessonBox.Margin = new Padding(0, 4, 8, 0);
        _generate.Margin = new Padding(0, 0, 6, 0);
        _reset.Margin = new Padding(0, 0, 6, 0);

        // 左: コード（書き方）と行の解説・書き方のポイント
        var leftTabs = new TabControl { Dock = DockStyle.Fill };
        var notesPage = new TabPage("行の解説（● の行）");
        notesPage.Controls.Add(_notes);
        var pointsPage = new TabPage("書き方のポイント（仕様）");
        pointsPage.Controls.Add(_points);
        leftTabs.TabPages.Add(notesPage);
        leftTabs.TabPages.Add(pointsPage);
        var leftSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        var codeHeader = new Label { Text = "書いたコード（書き換えて［生成する］を押すと、その結果が出ます）", Dock = DockStyle.Top, Height = 22, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent, Padding = new Padding(2, 4, 0, 0) };
        leftSplit.Panel1.Controls.Add(_editor);
        leftSplit.Panel1.Controls.Add(codeHeader);
        leftSplit.Panel2.Controls.Add(leftTabs);

        // 右: 生成されたもの
        var tokenBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 30, Padding = new Padding(4, 2, 4, 0) };
        tokenBar.Controls.AddRange([_tokensGeneric, _tokensCompiler, _tokenSource]);
        _tokensPage.Controls.Add(_tokens);
        _tokensPage.Controls.Add(tokenBar);

        var treeBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 30, Padding = new Padding(4, 2, 4, 0) };
        treeBar.Controls.AddRange([_treeSource, _hideTokens]);
        _treePage.Controls.Add(_tree);
        _treePage.Controls.Add(treeBar);

        _diagnostics.Columns.Add("重さ", 70);
        _diagnostics.Columns.Add("番号", 80);
        _diagnostics.Columns.Add("行", 50);
        _diagnostics.Columns.Add("内容", 600);
        var semanticSplit = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterWidth = 6 };
        semanticSplit.Panel1.Controls.Add(_diagnostics);
        semanticSplit.Panel1.Controls.Add(new Label { Text = "コンパイラーのエラー・警告（型の誤りなどは意味解析で見つかる）", Dock = DockStyle.Top, Height = 22, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent });
        semanticSplit.Panel2.Controls.Add(_facts);
        semanticSplit.Panel2.Controls.Add(new Label { Text = "意味解析で分かったこと（名前と型・スコープ・呼び出し先）", Dock = DockStyle.Top, Height = 22, Font = UiTheme.BoldFont, ForeColor = UiTheme.Accent });
        _semanticPage.Controls.Add(semanticSplit);

        var genBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, Padding = new Padding(4, 3, 4, 0) };
        genBar.Controls.Add(new Label { Text = "生成物", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
        genBar.Controls.Add(_artifactBox);
        genBar.Controls.Add(new Label { Text = "左の番号＝その行を作ったソースの行（押すとコードのその行へ）", AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(8, 6, 0, 0) });
        _generatedPage.Controls.Add(_generated);
        _generatedPage.Controls.Add(_artifactDescription);
        _generatedPage.Controls.Add(genBar);

        var mapBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 32, Padding = new Padding(4, 3, 4, 0) };
        mapBar.Controls.Add(new Label { Text = "生成物", AutoSize = true, Margin = new Padding(0, 6, 4, 0) });
        mapBar.Controls.Add(_mapArtifactBox);
        mapBar.Controls.Add(new Label { Text = "左のソースの行を押すと、その行から作られた行だけを強調します", AutoSize = true, ForeColor = UiTheme.Muted, Margin = new Padding(8, 6, 0, 0) });
        _mapPage.Controls.Add(_map);
        _mapPage.Controls.Add(mapBar);

        _runPage.Controls.Add(_runOutput);
        _conceptPage.Controls.Add(_concept);

        _right.TabPages.AddRange([_tokensPage, _treePage, _semanticPage, _generatedPage, _mapPage, _runPage, _conceptPage]);
        var rightPanel = new Panel { Dock = DockStyle.Fill };
        rightPanel.Controls.Add(_right);
        rightPanel.Controls.Add(_watch);

        var main = new SplitContainer { Dock = DockStyle.Fill, SplitterWidth = 6 };
        main.Panel1.Controls.Add(leftSplit);
        main.Panel2.Controls.Add(rightPanel);

        Controls.Add(main);
        Controls.Add(_stageDetail);
        Controls.Add(_pipeline);
        Controls.Add(_status);
        Controls.Add(bar);

        Load += (_, _) =>
        {
            main.SplitterDistance = Math.Max(300, Width * 2 / 5);
            leftSplit.SplitterDistance = Math.Max(160, leftSplit.Height * 3 / 5);
            semanticSplit.SplitterDistance = Math.Max(80, semanticSplit.Height / 3);
        };
    }

    private void WireEvents()
    {
        _lessonBox.SelectedIndexChanged += async (_, _) =>
        {
            if (_lessonBox.SelectedItem is Lesson lesson)
            {
                await ShowLessonAsync(lesson);
            }
        };
        _generate.Click += async (_, _) => await GenerateAsync();
        _reset.Click += async (_, _) =>
        {
            if (_lesson is not null)
            {
                await ShowLessonAsync(_lesson);
            }
        };
        _installTs.Click += async (_, _) => await InstallTypeScriptAsync();
        _optimize.CheckedChanged += async (_, _) => await ShowCachedAsync();

        _editor.CaretLineChanged += (_, line) => HighlightLine(line);
        _editor.CodeEdited += (_, _) =>
        {
            _status.Text = "コードを書き換えました。［生成する］で結果を作り直します。";
            _retokenize.Stop();
            _retokenize.Start();
        };
        _retokenize.Tick += (_, _) =>
        {
            _retokenize.Stop();
            RefreshGenericAnalysis(colorize: true);
        };

        _notes.SelectedIndexChanged += (_, _) =>
        {
            if (!_syncingNotes && _notes.SelectedItem is NoteItem note)
            {
                _editor.GoToLine(note.Note.Line);
                HighlightLine(note.Note.Line, fromNotes: true);
            }
        };

        _pipeline.StageClicked += (_, stage) => ShowStage(stage);
        _right.SelectedIndexChanged += (_, _) => _pipeline.SelectStage(ViewOf(_right.SelectedTab));

        _tokensGeneric.CheckedChanged += (_, _) => ShowTokens();
        _tokens.LineClicked += (_, line) => JumpTo(line);
        _tree.LineClicked += (_, line) => JumpTo(line);
        _hideTokens.CheckedChanged += (_, _) => _tree.SetHideTokens(_hideTokens.Checked);
        _generated.SourceLineClicked += (_, line) => JumpTo(line);
        _map.LineClicked += (_, line) => JumpTo(line);
        _artifactBox.SelectedIndexChanged += (_, _) =>
        {
            var artifact = _artifactBox.SelectedItem as GeneratedArtifact;
            _generated.SetArtifact(artifact);
            _generated.HighlightSource(_editor.CaretLine);
            _artifactDescription.Text = artifact?.Description ?? "";
        };
        _mapArtifactBox.SelectedIndexChanged += (_, _) =>
        {
            _map.SetData(_editor.Code, _mapArtifactBox.SelectedItem as GeneratedArtifact);
            _map.SelectLine(_editor.CaretLine);
        };
        _diagnostics.ItemActivate += (_, _) =>
        {
            if (_diagnostics.SelectedItems.Count > 0 && _diagnostics.SelectedItems[0].Tag is Diagnostic d)
            {
                JumpTo(d.Line);
            }
        };
        _facts.DoubleClick += (_, _) =>
        {
            if (_facts.SelectedItem is string fact && int.TryParse(fact.Split(' ')[0], out var line))
            {
                JumpTo(line);
            }
        };
        _services.DefinitionsChanged += (_, _) =>
        {
            if (_language is not null)
            {
                RefreshGenericAnalysis(colorize: true);
            }
        };
    }

    // ───────────── 言語・レッスンを開く ─────────────

    public async Task SetLanguageAsync(LanguageInfo language, string? lessonId = null)
    {
        var changed = _language?.Code != language.Code;
        _language = language;
        if (changed || _lessonBox.Items.Count == 0)
        {
            _lessonBox.BeginUpdate();
            _lessonBox.Items.Clear();
            foreach (var lesson in _services.LessonsOf(language.Code))
            {
                _lessonBox.Items.Add(lesson);
            }

            _lessonBox.EndUpdate();
        }

        var tool = await ToolStatusAsync(language.Code);
        _installTs.Visible = language.Code == "typescript" && tool is null;
        var color = UiTheme.VendorColor(language.Vendor);
        _pipeline.SetStages(language.Pipeline, color, stage => Badge(stage, tool is not null));

        var target = lessonId is null ? null : _lessonBox.Items.Cast<Lesson>().FirstOrDefault(l => l.Id == lessonId);
        if (target is not null && !ReferenceEquals(_lessonBox.SelectedItem, target))
        {
            _lessonBox.SelectedItem = target;
        }
        else if (_lessonBox.SelectedIndex < 0 && _lessonBox.Items.Count > 0)
        {
            _lessonBox.SelectedIndex = 0;
        }
    }

    private async Task<(string Tool, string Version)?> ToolStatusAsync(string langCode)
    {
        if (!_toolStatus.TryGetValue(langCode, out var status))
        {
            status = await _services.Generation.GetToolAsync(langCode);
            _toolStatus[langCode] = status;
        }

        return status;
    }

    private string Badge(PipelineStage stage, bool hasTool)
    {
        var code = _language?.Code ?? "";
        return stage.View switch
        {
            StageView.Source => "",
            StageView.Tokens => hasTool && code is "csharp" or "vb" or "python" or "powershell" ? "本物＋定義" : "定義で再現",
            StageView.Tree => hasTool && code is "csharp" or "vb" or "java" or "python" or "powershell" ? "本物" : "簡易構造",
            StageView.Semantic => hasTool ? "本物（診断）" : "図解",
            _ => hasTool ? "本物" : "図解",
        };
    }

    private async Task ShowLessonAsync(Lesson lesson)
    {
        _cts?.Cancel();
        _lesson = lesson;
        _result = null;
        _editor.Code = lesson.Code;
        _editor.SetNoteLines(lesson.LineNotes.Select(n => n.Line));
        _notes.BeginUpdate();
        _notes.Items.Clear();
        foreach (var note in lesson.LineNotes)
        {
            _notes.Items.Add(new NoteItem(note));
        }

        _notes.EndUpdate();
        _points.Text = string.Join(Environment.NewLine + Environment.NewLine, lesson.Points.Select(p => "・" + p))
            + Environment.NewLine + Environment.NewLine + "根拠にした公式ページ: " + lesson.SpecUrl;
        _watch.Text = "見どころ: " + lesson.WatchPoint;
        ShowConcept();
        RefreshGenericAnalysis(colorize: true);
        ClearGenerated();
        await ShowCachedAsync();
    }

    private async Task ShowCachedAsync()
    {
        if (_language is null || _lesson is null)
        {
            return;
        }

        var tool = await ToolStatusAsync(_language.Code);
        if (tool is null)
        {
            _status.Text = _language.RealKind == RealGenerationKind.ConceptOnly
                ? $"このPCには {_language.Name} の公式ツールが無いので、図解と本アプリの解析で学びます（［図解・公式のコマンド］を参照）。"
                : $"{_language.RealToolLabel} が見つかりません。";
            _generate.Enabled = false;
            if (_language.RealKind == RealGenerationKind.ConceptOnly)
            {
                _right.SelectedTab = _conceptPage;
            }

            return;
        }

        _generate.Enabled = true;
        var cached = await _services.Generation.GetCachedAsync(_language.Code, _editor.Code, Options());
        if (cached is not null)
        {
            ShowResult(cached);
        }
        else
        {
            _status.Text = $"［生成する］を押すと、{tool.Value.Tool} {tool.Value.Version} で本物を生成します。";
        }
    }

    private GenerationOptions Options() => new(_optimize.Checked, _run.Checked);

    // ───────────── 生成する ─────────────

    public async Task GenerateAsync()
    {
        if (_language is null)
        {
            return;
        }

        _cts?.Cancel();
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        var language = _language;
        _generate.Enabled = false;
        _status.Text = $"生成中…（{language.RealToolLabel}。初回はツールの起動に数秒かかります）";
        UseWaitCursor = true;
        try
        {
            var result = await Task.Run(() => _services.Generation.GenerateAsync(language.Code, _editor.Code, Options(), useCache: true, token), token);
            if (!token.IsCancellationRequested && _language == language)
            {
                ShowResult(result);
            }
        }
        catch (OperationCanceledException)
        {
            // 別のレッスンに切り替えた
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception or System.Text.Json.JsonException)
        {
            _status.Text = "生成できませんでした: " + ex.Message;
        }
        finally
        {
            UseWaitCursor = false;
            _generate.Enabled = true;
        }
    }

    private void ShowResult(GenerationResult result)
    {
        _result = result;
        _status.Text = result.IsReal
            ? $"本物: {result.ToolName} {result.ToolVersion} で生成（{result.ElapsedMs:N0} ms{(result.FromCache ? "・DB のキャッシュから表示" : "")}）"
              + (result.HasErrors ? $"　エラー {result.Diagnostics.Count(d => d.Severity == "error")} 件" : "")
            : result.Note;

        // 字句
        _tokensCompiler.Enabled = result.CompilerTokens is { Count: > 0 };
        if (!_tokensCompiler.Enabled)
        {
            _tokensGeneric.Checked = true;
        }

        ShowTokens();

        // 構文木（コンパイラーの本物が無ければ、本アプリの簡易構造）
        ShowTree();

        // 意味解析
        _diagnostics.BeginUpdate();
        _diagnostics.Items.Clear();
        foreach (var d in result.Diagnostics)
        {
            var item = new ListViewItem([d.Severity == "error" ? "エラー" : "警告", d.Code, d.Line.ToString(System.Globalization.CultureInfo.InvariantCulture), d.Message]) { Tag = d };
            item.ForeColor = d.Severity == "error" ? UiTheme.Warn : UiTheme.Caution;
            _diagnostics.Items.Add(item);
        }

        if (result.Diagnostics.Count == 0)
        {
            _diagnostics.Items.Add(new ListViewItem(["なし", "", "", result.IsReal ? "エラー・警告はありません。" : "（本物のコンパイラーで検査していません）"]));
        }

        _diagnostics.EndUpdate();
        _facts.BeginUpdate();
        _facts.Items.Clear();
        foreach (var fact in result.SemanticFacts)
        {
            _facts.Items.Add(fact);
        }

        _facts.EndUpdate();

        // 生成物と対応図
        _artifactBox.BeginUpdate();
        _mapArtifactBox.BeginUpdate();
        _artifactBox.Items.Clear();
        _mapArtifactBox.Items.Clear();
        foreach (var artifact in result.Artifacts)
        {
            _artifactBox.Items.Add(artifact);
            if (artifact.HasMapping)
            {
                _mapArtifactBox.Items.Add(artifact);
            }
        }

        _artifactBox.EndUpdate();
        _mapArtifactBox.EndUpdate();
        if (_artifactBox.Items.Count > 0)
        {
            _artifactBox.SelectedIndex = 0;
        }
        else
        {
            _generated.SetArtifact(null);
            _artifactDescription.Text = result.Note;
        }

        if (_mapArtifactBox.Items.Count > 0)
        {
            _mapArtifactBox.SelectedIndex = 0;
        }
        else
        {
            _map.SetData(_editor.Code, null);
        }

        _runOutput.Text = result.RunOutput.Length > 0
            ? result.RunOutput.Replace("\n", Environment.NewLine, StringComparison.Ordinal)
              + Environment.NewLine + Environment.NewLine + (result.RunExitCode is { } code ? $"（終了コード {code}・{result.RunElapsedMs:N0} ms）" : "")
            : result.IsReal ? "（実行していません。［作ったプログラムを実行］に印を付けて生成すると、ここに出ます）" : "（図解のみ）";
        ShowConcept();
        HighlightLine(_editor.CaretLine);
    }

    private void ClearGenerated()
    {
        _tokensCompiler.Enabled = false;
        _tokensGeneric.Checked = true;
        _diagnostics.Items.Clear();
        _facts.Items.Clear();
        _artifactBox.Items.Clear();
        _mapArtifactBox.Items.Clear();
        _generated.SetArtifact(null);
        _map.SetData(_editor.Code, null);
        _artifactDescription.Text = "";
        _runOutput.Text = "";
        ShowTree();
    }

    // ───────────── 本アプリの解析（定義に基づく字句・簡易構造） ─────────────

    private void RefreshGenericAnalysis(bool colorize)
    {
        if (_language is null)
        {
            return;
        }

        _genericTokens = _services.Tokenize(_language, _editor.Code);
        if (colorize)
        {
            _editor.Colorize(_genericTokens);
        }

        ShowTokens();
        if (_result?.Tree is null)
        {
            ShowTree();
        }
    }

    private void ShowTokens()
    {
        if (_language is null)
        {
            return;
        }

        var useCompiler = _tokensCompiler.Checked && _result?.CompilerTokens is { Count: > 0 };
        var tokens = useCompiler ? Reclassify(_result!.CompilerTokens!) : _genericTokens;
        var lex = _services.LexFor(_language);
        _tokenSource.Text = useCompiler
            ? _result!.CompilerTokenSource
            : $"本アプリの字句解析: 予約語 {lex.Reserved.Count}・文脈キーワード {lex.Contextual.Count}・将来の予約 {lex.Future.Count} 語を DB の定義から使用（{tokens.Count(t => !t.IsTrivia)} トークン）";
        _tokens.SetTokens(tokens, Describe);
        _tokens.SelectLine(_editor.CaretLine);
    }

    /// <summary>コンパイラーが「名前」としか言わないトークン（Python の NAME など）も、DB の定義でキーワードかどうかを付け直す。</summary>
    private List<Token> Reclassify(List<Token> tokens)
    {
        if (_language is null)
        {
            return tokens;
        }

        var lex = _services.LexFor(_language);
        return tokens.Select(t => t.Kind != TokenKind.Identifier ? t
            : lex.Reserved.Contains(t.Text) ? t with { Kind = TokenKind.Reserved }
            : lex.Contextual.Contains(t.Text) ? t with { Kind = TokenKind.Contextual }
            : t).ToList();
    }

    private string Describe(Token token)
    {
        if (_language is null)
        {
            return token.Text;
        }

        var text = $"{UiTheme.TokenLabel(token.Kind)}: {token.Text}（{token.Line} 行 {token.Column} 文字目）";
        var item = _services.LexFor(_language).Find(token.Kind, token.Text, _language.Lex.CaseInsensitiveKeywords);
        if (item is not null)
        {
            text += $"\n定義: {item.Summary}\n公式: {item.DocUrl}\n（取得元 {item.SourceCode}・{item.FirstSeenAt:yyyy-MM-dd} に記録）";
        }
        else if (token.Kind == TokenKind.Identifier)
        {
            text += "\n予約語の定義に無いので、名前（識別子）として読んだ。";
        }

        return text;
    }

    private void ShowTree()
    {
        if (_language is null)
        {
            return;
        }

        if (_result?.Tree is { } real)
        {
            _treeSource.Text = _result.TreeSource + $"（ノード {real.Count():N0} 個）";
            _hideTokens.Enabled = true;
            _tree.SetTree(real, _hideTokens.Checked);
        }
        else
        {
            var block = BlockTreeBuilder.Build(_genericTokens, _language);
            _treeSource.Text = "本アプリの簡易構造（ブロックの入れ子）" + (_result?.IsReal == true ? "。この言語のコンパイラーは構文木を外に出さないため" : "");
            _hideTokens.Enabled = false;
            _tree.SetTree(block, hideTokens: false);
        }

        _tree.SelectLine(_editor.CaretLine);
    }

    private void ShowConcept()
    {
        if (_language is null || _lesson is null)
        {
            return;
        }

        var lines = new List<string>();
        if (_lesson.ConceptualOutput.Length > 0)
        {
            lines.Add(_lesson.ConceptualOutput.Trim());
            lines.Add("");
        }

        lines.Add("【この言語の生成の段（図の各段の説明）】");
        foreach (var (stage, i) in _language.Pipeline.Select((s, i) => (s, i)))
        {
            lines.Add($"{i + 1}. {stage.Name}: {stage.Detail}");
        }

        if (_language.ManualCommand.Length > 0)
        {
            lines.Add("");
            lines.Add("【公式のツールで本物を見るコマンド】");
            lines.Add(_language.ManualCommand);
        }

        lines.Add("");
        lines.Add("【このPCの状態】 " + (_toolStatus.TryGetValue(_language.Code, out var t) && t is { } tool ? $"{tool.Tool} {tool.Version} があるので本物を生成できます。" : _language.RealToolLabel));
        // 解説やコマンドの文は \n で改行しているので、TextBox が改行として表示できる \r\n にそろえる
        _concept.Text = string.Join("\n", lines).Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", Environment.NewLine, StringComparison.Ordinal);
    }

    // ───────────── 行の連動 ─────────────

    private void JumpTo(int line)
    {
        if (line <= 0)
        {
            return;
        }

        _editor.GoToLine(line);
        HighlightLine(line);
    }

    private void HighlightLine(int line, bool fromNotes = false)
    {
        _tokens.SelectLine(line);
        _tree.SelectLine(line);
        _generated.HighlightSource(line);
        _map.SelectLine(line);
        if (!fromNotes && !_syncingNotes)
        {
            // コードの行を選んだら、その行の解説も選ぶ（解説の側の「行へ移動」は起こさない）
            var index = _notes.Items.Cast<NoteItem>().ToList().FindIndex(n => n.Note.Line == line);
            if (index >= 0 && _notes.SelectedIndex != index)
            {
                _syncingNotes = true;
                _notes.SelectedIndex = index;
                _syncingNotes = false;
            }
        }
    }

    private void ShowStage(PipelineStage stage)
    {
        _stageDetail.Text = $"{stage.Name}（{stage.Input} → {stage.Output}）: {stage.Detail}";
        _right.SelectedTab = stage.View switch
        {
            StageView.Tokens => _tokensPage,
            StageView.Tree => _treePage,
            StageView.Semantic => _semanticPage,
            StageView.Generated => _result?.Artifacts.Any(a => a.HasMapping) == true ? _mapPage : _generatedPage,
            StageView.Run => _runPage,
            _ => _right.SelectedTab,
        };
        if (stage.View == StageView.Source)
        {
            _editor.Focus();
        }

        if (_language?.RealKind == RealGenerationKind.ConceptOnly && stage.View is StageView.Generated or StageView.Run or StageView.Semantic)
        {
            _right.SelectedTab = _conceptPage;
        }
    }

    private StageView ViewOf(TabPage? page) =>
        page == _tokensPage ? StageView.Tokens
        : page == _treePage ? StageView.Tree
        : page == _semanticPage ? StageView.Semantic
        : page == _runPage ? StageView.Run
        : page == _generatedPage || page == _mapPage ? StageView.Generated
        : StageView.Source;

    // ───────────── TypeScript の導入 ─────────────

    private async Task InstallTypeScriptAsync()
    {
        var latest = _services.Definitions.GetVersions("typescript").FirstOrDefault(v => v.Channel == "安定版")?.Version ?? "latest";
        var answer = MessageBox.Show(
            $"npm で TypeScript {latest}（DB に取り込んだ最新の安定版）を、このアプリ専用のフォルダーに入れます。\n\n入れる場所: {_services.Tools.TypeScriptToolDirectory}\n大きさ: 約 30 MB（ほかのアプリや PATH は変えません）\n\nよろしいですか？",
            "TypeScript を導入", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer != DialogResult.Yes)
        {
            return;
        }

        _installTs.Enabled = false;
        _status.Text = "TypeScript を導入しています（npm install。1 分ほどかかります）…";
        UseWaitCursor = true;
        try
        {
            var result = await _services.Generation.TypeScript.InstallAsync(latest, CancellationToken.None);
            _toolStatus.Remove("typescript");
            var tool = await ToolStatusAsync("typescript");
            _status.Text = tool is null ? "導入できませんでした: " + result.Combined : $"TypeScript {tool.Value.Version} を導入しました。［生成する］で本物を生成できます。";
            if (_language is not null)
            {
                await SetLanguageAsync(_language, _lesson?.Id);
                await ShowCachedAsync();
            }
        }
        catch (InvalidOperationException ex)
        {
            _status.Text = ex.Message;
        }
        finally
        {
            UseWaitCursor = false;
            _installTs.Enabled = true;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _cts?.Cancel();
            _cts?.Dispose();
            _retokenize.Dispose();
        }

        base.Dispose(disposing);
    }

    private sealed record NoteItem(LineNote Note)
    {
        public override string ToString() => $"{Note.Line,3} 行: {Note.Note}";
    }
}
