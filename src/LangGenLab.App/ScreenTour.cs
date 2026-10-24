using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using LangGenLab.Core.Catalog;

namespace LangGenLab.App;

/// <summary>
/// --shots: 画面を順に開いて、本当に生成した状態を撮影する（README と確認用）。
/// 撮影は PrintWindow で自分のウィンドウだけを写す（前面化に失敗しても、ほかのウィンドウを写さない）。
/// </summary>
internal sealed partial class ScreenTour
{
    private readonly MainForm _form;
    private readonly string _folder;

    public ScreenTour(MainForm form, string folder)
    {
        _form = form;
        _folder = folder;
    }

    public async Task RunAsync()
    {
        Directory.CreateDirectory(_folder);
        _form.WindowState = FormWindowState.Normal;
        _form.Size = new Size(1500, 920);
        await Settle(1500);

        await Shot("01_全体図", async () => await Tab(0, "csharp"));
        await Shot("02_言語の構造_CSharp", async () => await Tab(1, "csharp"));

        await Lesson("csharp", "csharp-01-hello");
        await Shot("03_生成の過程_CSharp_字句", () => Right(0, 4));
        await Shot("04_生成の過程_CSharp_構文木", () => Right(1, 5));
        await Shot("05_生成の過程_CSharp_意味解析", () => Right(2, 5));
        await Shot("06_生成の過程_CSharp_IL", () => Right(3, 5));
        await Shot("07_生成の過程_CSharp_対応図", () => Right(4, 5));
        await Shot("08_生成の過程_CSharp_実行結果", () => Right(5, 5));

        await Lesson("csharp", "csharp-06-special");
        await Shot("09_CSharp_async_状態機械", () => Right(3, 7));

        await Lesson("vb", "vb-04-func");
        await Shot("10_VB_ByRef_対応図", () => Right(4, 7));

        await Lesson("fsharp", "fsharp-06-special");
        await Shot("11_FSharp_単位と計算式_IL", () => Right(3, 4));

        await Lesson("typescript", "typescript-06-special");
        await Shot("12_TypeScript_enum_対応図", () => Right(4, 1));

        await Lesson("powershell", "powershell-06-special");
        await Shot("13_PowerShell_構文木", () => Right(1, 7));

        await Lesson("java", "java-05-types");
        await Shot("14_Java_record_バイトコード", () => Right(3, 11));
        await Shot("15_Java_構文木", () => Right(1, 11));

        await Lesson("plsql", "plsql-06-special");
        if (Core.Environments.RuntimeManifest.Load(Path.Combine(Core.Generation.ToolLocator.DefaultDataDirectory, "tools"), "oracle") is not null)
        {
            await Shot("16_PLSQL_PLScope_対応図", () => Right(4, 12));
            await Shot("17_PLSQL_PLScope_入れ子", () => Right(1, 12));
        }
        else
        {
            // Oracle の実行環境が無い PC では、図解と本アプリの簡易構造を撮る
            await Shot("16_PLSQL_図解", () => Right(6, 6));
            await Shot("17_PLSQL_簡易構造", () => Right(1, 6));
        }

        await Lesson("python", "python-04-func");
        await Shot("18_Python_クロージャ_バイトコード", () => Right(4, 8));
        await Shot("19_Python_シンボル表", () => Right(2, 8));

        await Lesson("rust", "rust-02-vars");
        await Shot("20_Rust_LLVM_IR_対応図", () => Right(4, 4));
        await Shot("21_Rust_MIR", () => Right(3, 4));

        await Lesson("go", "go-06-special");
        await Shot("22_Go_アセンブリ_対応図", () => Right(4, 13));

        await Lesson("ruby", "ruby-05-types");
        await Shot("23_Ruby_YARV_対応図", () => Right(4, 9));

        await Lesson("php", "php-05-types");
        await Shot("24_PHP_opcode_対応図", () => Right(4, 6));

        await Shot("25_言語の比較", async () =>
        {
            await Tab(3, "csharp");
            var compare = _form.Compare;
            var button = FindButton(compare, "両方を生成して比べる");
            button?.PerformClick();
            await Settle(9000);
        });
        await Shot("26_版の歴史_Java", async () => await Tab(4, "java"));
        await Shot("27_版の歴史_Python", async () => await Tab(4, "python"));
        await Shot("28_定義の更新_取得前", async () => await Tab(5, "csharp"));
        await Shot("29_定義の更新_STEP1を実行", async () =>
        {
            // 画面の［STEP 1］を本当に押して、26 か所の公式ページから取得する（終わるまで待つ）
            var button = _form.DefinitionUpdate.FetchButton;
            button.PerformClick();
            await Settle(1500);
            var limit = DateTime.Now.AddMinutes(4);
            while (!button.Enabled && DateTime.Now < limit)
            {
                await Settle(500);
            }

            await Settle(800);
        });
        await Shot("30_更新履歴", async () => await Tab(6, "csharp"));
        await Shot("31_実行環境_一覧", async () => await Tab(7, "csharp"));
        await Shot("32_実行環境_最新版を確認", async () =>
        {
            // 画面の［STEP 1］を本当に押して、各実行環境の公式の配布元に最新版を問い合わせる（終わるまで待つ）。
            // タブを開いたときの読み込みが終わってボタンが押せるようになるのを待ってから押す
            var button = _form.Environments.CheckButton;
            var limit = DateTime.Now.AddMinutes(3);
            while (!button.Enabled && DateTime.Now < limit)
            {
                await Settle(500);
            }

            button.PerformClick();
            await Settle(1500);
            limit = DateTime.Now.AddMinutes(3);
            while (!button.Enabled && DateTime.Now < limit)
            {
                await Settle(500);
            }

            await Settle(800);
        });

        _form.Close();
    }

    private async Task Tab(int index, string language)
    {
        _form.SelectLanguage(language);
        if (_form.Tabs.SelectedIndex != index)
        {
            _form.Tabs.SelectedIndex = index;
        }

        await _form.LoadTabAsync();
        await Settle(900);
    }

    private async Task Lesson(string language, string lessonId)
    {
        await Tab(2, language);
        var view = _form.Generation;
        await view.SetLanguageAsync(LanguageCatalog.Get(language), lessonId);
        await Settle(600);
        if (view.GenerateButton.Enabled)
        {
            await view.GenerateAsync();
        }

        await Settle(800);
    }

    private Task Right(int tab, int line)
    {
        var view = _form.Generation;
        view.RightTabs.SelectedIndex = tab;
        var editor = FindEditor(view);
        editor?.GoToLine(line);
        editor?.TextBox.Focus();

        // 行を選んだ扱いにして、各図の強調を出す
        var method = typeof(Views.GenerationView).GetMethod("HighlightLine", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        method?.Invoke(view, [line, false]);
        return Settle(700);
    }

    private static Controls.CodeEditor? FindEditor(Control root) =>
        root is Controls.CodeEditor editor ? editor : root.Controls.Cast<Control>().Select(FindEditor).FirstOrDefault(e => e is not null);

    private static Button? FindButton(Control root, string text) =>
        root is Button b && b.Text == text ? b : root.Controls.Cast<Control>().Select(c => FindButton(c, text)).FirstOrDefault(x => x is not null);

    private async Task Shot(string name, Func<Task> prepare)
    {
        await prepare();
        await Settle(500);
        var path = Path.Combine(_folder, name + ".png");
        using var bitmap = new Bitmap(_form.Width, _form.Height);
        using (var g = Graphics.FromImage(bitmap))
        {
            var hdc = g.GetHdc();
            try
            {
                PrintWindow(_form.Handle, hdc, 2);
            }
            finally
            {
                g.ReleaseHdc(hdc);
            }
        }

        bitmap.Save(path, ImageFormat.Png);
    }

    private static async Task Settle(int milliseconds)
    {
        var end = DateTime.Now.AddMilliseconds(milliseconds);
        while (DateTime.Now < end)
        {
            Application.DoEvents();
            await Task.Delay(50);
        }
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PrintWindow(IntPtr hwnd, IntPtr hdc, uint flags);
}
