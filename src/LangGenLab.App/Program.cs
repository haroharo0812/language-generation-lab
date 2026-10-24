using System.Runtime.InteropServices;
using LangGenLab.Core.Data;
using LangGenLab.Core.Seed;
using LangGenLab.Core.Sources;
using Microsoft.Data.SqlClient;

namespace LangGenLab.App;

internal static partial class Program
{
    /// <summary>
    /// 起動の入口。引数なしなら画面を開く。コマンドとしても使える:
    ///   --update [--apply-all]   公式から取得して差分を記録（--apply-all なら反映まで）
    ///   --export-seed &lt;file&gt;    いまの DB の定義を、同梱の初期定義（seed.json）として書き出す
    ///   --shots &lt;folder&gt;        画面を順に開いて撮影する（説明書・確認用）
    ///   --selftest               DB とツールの確認だけ行って終わる
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        var startWatch = System.Diagnostics.Stopwatch.StartNew();
        AppServices.Trace("Main", startWatch);
        ApplicationConfiguration.Initialize();
        var config = AppConfig.Load();
        var db = new SqlDatabase(config.ConnectionString);
        var services = new AppServices(db);
        var cli = args.Length > 0 && args[0] is "--update" or "--export-seed" or "--selftest";
        if (cli)
        {
            AttachConsole(-1);
        }

        string startup;
        try
        {
            startup = services.Prepare();
        }
        catch (SqlException ex)
        {
            var message = $"SQL Server に接続できません（{db.ServerName}）。\n\n{ex.Message}\n\nSQL Server Express（インスタンス名 SQLEXPRESS）が動いているか確かめてください。" +
                          "\n接続先は実行ファイルと同じフォルダーの appsettings.json で変えられます。";
            if (cli)
            {
                Console.Error.WriteLine(message);
            }
            else
            {
                MessageBox.Show(message, "コード生成ラボ", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }

            return 2;
        }

        if (cli)
        {
            return RunCommand(args, services, startup).GetAwaiter().GetResult();
        }

        AppServices.Trace("Prepare 完了", startWatch);
        using var form = new MainForm(services, startup);
        AppServices.Trace("MainForm 作成", startWatch);
        form.Shown += (_, _) => AppServices.Trace("画面表示", startWatch);
        if (args.Length >= 2 && args[0] == "--shots")
        {
            var tour = new ScreenTour(form, args[1]);
            form.Shown += async (_, _) => await tour.RunAsync();
        }

        Application.Run(form);
        return 0;
    }

    private static async Task<int> RunCommand(string[] args, AppServices services, string startup)
    {
        if (startup.Length > 0)
        {
            Console.WriteLine(startup);
        }

        switch (args[0])
        {
            case "--selftest":
            {
                var summary = services.Definitions.GetSummary();
                Console.WriteLine($"DB {services.Db.DatabaseName}: 字句 {summary.ItemCount}・版 {summary.VersionCount}・機能 {summary.FeatureCount}・レッスン {services.Lessons.Count}");
                foreach (var lang in Core.Catalog.LanguageCatalog.All)
                {
                    var tool = await services.Generation.GetToolAsync(lang.Code);
                    Console.WriteLine($"  {lang.Name,-14} {(tool is { } t ? "本物で生成: " + t.Tool + " " + t.Version : "図解（" + lang.RealToolLabel + "）")}");
                }

                return summary.ItemCount > 0 && services.Lessons.Count > 0 ? 0 : 1;
            }

            case "--export-seed":
            {
                if (args.Length < 2)
                {
                    Console.Error.WriteLine("書き出し先のファイルを指定してください。");
                    return 9;
                }

                var seed = new SeedFile { FetchedAt = DateTime.Now, Note = "公式ページから取得して反映した定義（コード生成ラボの --export-seed で作成）" };
                foreach (var source in SourceCatalog.All)
                {
                    seed.Records.AddRange(services.Definitions.GetSourceSnapshot(source.Code).Select(r => SeedRecord.From(r, source.Code)));
                }

                await File.WriteAllTextAsync(args[1], seed.ToJson());
                Console.WriteLine($"{seed.Records.Count} 件を書き出しました: {args[1]}");
                return 0;
            }

            default:
            {
                using var fetcher = new HttpPageFetcher();
                var service = new UpdateService(services.Definitions, fetcher);
                var progress = new Progress<UpdateProgress>(p =>
                {
                    if (p.Message.StartsWith("完了", StringComparison.Ordinal) || p.Message.StartsWith("失敗", StringComparison.Ordinal))
                    {
                        Console.WriteLine($"[{p.Done}/{p.Total}] {p.Message}");
                    }
                });
                var outcome = await service.FetchAsync(SourceCatalog.All, Environment.UserName + "（コマンド）", progress, CancellationToken.None);
                Console.WriteLine($"取得 {outcome.Ok + outcome.Fail} か所: 成功 {outcome.Ok}・失敗 {outcome.Fail}・差分 {outcome.DiffCount} 件（反映を止めたもの {outcome.BlockedCount} 件）");
                if (args.Contains("--apply-all"))
                {
                    var ids = services.Definitions.GetDiffs(outcome.RunId).Where(d => !d.Applied && d.BlockedReason.Length == 0).Select(d => d.Id).ToList();
                    var applied = services.Definitions.Apply(ids, Environment.UserName + "（コマンド）");
                    Console.WriteLine($"{applied} 件を反映しました。");
                }

                return outcome.Fail > 0 ? 1 : 0;
            }
        }
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(int processId);
}
