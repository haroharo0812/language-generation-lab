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
    ///   --env-status [--latest] [--preview]   実行環境の状態（--latest なら公式の最新版も確かめる）
    ///   --env-install &lt;key|all&gt; [--preview] [--force]   実行環境を作成・最新化する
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
        var cli = args.Length > 0 && args[0] is "--update" or "--export-seed" or "--selftest" or "--env-status" or "--env-install";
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

            case "--env-status":
            {
                var statuses = await services.Environments.GetStatusesAsync(args.Contains("--latest"), args.Contains("--preview"), null, CancellationToken.None);
                foreach (var s in statuses)
                {
                    Console.WriteLine($"{s.Definition.Key,-10} {s.Definition.Title,-34} 使用 {(s.InUseVersion ?? "-") + (s.InUseOrigin.Length > 0 ? "（" + s.InUseOrigin + "）" : ""),-30} PC {s.SystemVersion ?? "-",-16} 最新 {s.Latest?.Version ?? (s.LatestError.Length > 0 ? "確認失敗: " + s.LatestError : "-"),-20} {s.StateText}");
                }

                return 0;
            }

            case "--env-install":
            {
                if (args.Length < 2)
                {
                    Console.Error.WriteLine("実行環境のキー（dotnet・java・python・pwsh・node・typescript・go・rust・ruby・php・oracle）か all を指定してください。");
                    return 9;
                }

                var targets = args[1] == "all" ? Core.Environments.EnvironmentManager.All.ToList() : args[1].Split(',').Select(Core.Environments.EnvironmentManager.Find).ToList();
                var progress = new ConsoleProgress();
                var failed = 0;
                foreach (var target in targets)
                {
                    try
                    {
                        var outcome = await services.Environments.InstallAsync(target, args.Contains("--preview"), args.Contains("--force"), progress, CancellationToken.None, Environment.UserName + "（コマンド）");
                        Console.WriteLine("=> " + outcome.Message);
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException)
                    {
                        failed++;
                        Console.Error.WriteLine($"=> {target.Title}: 失敗 {ex.Message}");
                    }
                }

                return failed > 0 ? 1 : 0;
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

    /// <summary>進み具合をコンソールに出す（ダウンロード中の途中経過は 30 秒に 1 回）。</summary>
    private sealed class ConsoleProgress : IProgress<Core.Environments.RuntimeProgress>
    {
        private DateTime _lastTransient = DateTime.MinValue;

        public void Report(Core.Environments.RuntimeProgress value)
        {
            if (value.Transient)
            {
                // ダウンロード中の途中経過は、30 秒に 1 回だけ出す
                if (DateTime.Now - _lastTransient < TimeSpan.FromSeconds(30))
                {
                    return;
                }

                _lastTransient = DateTime.Now;
            }

            Console.WriteLine("  " + value.Message);
        }
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AttachConsole(int processId);
}
