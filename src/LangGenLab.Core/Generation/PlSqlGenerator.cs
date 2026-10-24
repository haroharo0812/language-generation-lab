using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using LangGenLab.Core.Environments;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Generation;

/// <summary>
/// PL/SQL を、本物の Oracle Database（［⑧ 実行環境］で作る Oracle AI Database Free のコンテナー）でコンパイル・実行する。
/// PL/SQL コンパイラーが記録する PL/Scope（識別子と SQL 文）・コンパイルエラー・オブジェクトの大きさ・依存関係を
/// データディクショナリ（DBA_IDENTIFIERS など）から読み出し、ソースの行と対応づける。
/// 無名ブロックは保存されず PL/Scope も残らないので、同じ中身をプロシージャ LGL$LESSON として一時的にコンパイルして調べ、
/// 実行は無名ブロックそのままで行う。
/// </summary>
public sealed partial class PlSqlGenerator : ILanguageGenerator
{
    public const string TempProcedure = "LGL$LESSON";

    private readonly ToolLocator _tools;

    public PlSqlGenerator(ToolLocator tools)
    {
        _tools = tools;
    }

    public async Task<(string Tool, string Version)?> GetToolAsync(CancellationToken cancellationToken)
    {
        var manifest = RuntimeManifest.Load(_tools.ToolsRoot, "oracle");
        if (manifest is null)
        {
            return null;
        }

        var docker = await _tools.GetAsync("docker", cancellationToken).ConfigureAwait(false);
        return docker.Found ? ("Oracle AI Database Free", manifest.Version) : null;
    }

    /// <summary>レッスンのコードの中の CREATE 文 1 つ（プログラムの名前・種類と、レッスンの何行目から始まるか）。</summary>
    public sealed record Unit(string Name, string Type, int StartLine);

    public async Task<GenerationResult> GenerateAsync(string code, GenerationOptions options, CancellationToken cancellationToken)
    {
        var result = new GenerationResult { LangCode = "plsql" };
        var tool = await GetToolAsync(cancellationToken).ConfigureAwait(false);
        if (tool is null)
        {
            result.Note = "PL/SQL は Oracle Database の中で動く言語です。［⑧ 実行環境］で「Oracle AI Database Free」を作成すると、本物のコンパイル結果（PL/Scope など）を表示できます。";
            return result;
        }

        var docker = (await _tools.GetAsync("docker", cancellationToken).ConfigureAwait(false)).Path!;
        var watch = Stopwatch.StartNew();
        try
        {
            await Docker.EnsureEngineAsync(_tools, null, cancellationToken).ConfigureAwait(false);
            await OracleRuntime.EnsureRunningAsync(docker, null, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or TimeoutException)
        {
            result.Note = "Oracle のコンテナーを起動できませんでした: " + ex.Message;
            return result;
        }

        var normalized = code.Replace("\r\n", "\n", StringComparison.Ordinal);
        var units = FindUnits(normalized);
        var anonymous = units.Count == 0;
        string compileText;
        if (anonymous)
        {
            var wrapped = AsProcedure(normalized);
            compileText = wrapped?.Text ?? "";
            units = wrapped is { } w ? [new Unit(TempProcedure, "PROCEDURE", w.StartLine)] : [];
        }
        else
        {
            compileText = normalized;
        }

        var script = BuildScript(compileText, units, anonymous ? normalized : null, options.Optimize ? 3 : 2);
        var run = await OracleRuntime.SqlPlusAsync(docker, script, TimeSpan.FromMinutes(3), cancellationToken).ConfigureAwait(false);
        result.IsReal = true;
        result.ToolName = "Oracle AI Database Free（PL/SQL コンパイラー・PL/Scope）";
        result.ToolVersion = tool.Value.Version;
        result.CommandLine = "docker exec -i " + OracleRuntime.ContainerName + " sqlplus -s / as sysdba（PDB " + OracleRuntime.Pdb + "・スキーマ " + OracleRuntime.LessonSchema +
                             "・PLSCOPE_SETTINGS='IDENTIFIERS:ALL, STATEMENTS:ALL'・PLSQL_OPTIMIZE_LEVEL=" + (options.Optimize ? 3 : 2) + "）";
        result.ElapsedMs = watch.ElapsedMilliseconds;
        result.Note = anonymous
            ? "無名ブロックは保存されないため、同じ中身をプロシージャ " + TempProcedure + " として一時的にコンパイルして PL/Scope を調べ（調べたら消す）、実行は無名ブロックのまま行いました。"
            : "CREATE 文でコンパイルした結果は、スキーマ " + OracleRuntime.LessonSchema + " に保存されています（DBA_OBJECTS・DBA_SOURCE で見られる）。";

        Apply(run.Combined, units, result);
        result.Success = !result.HasErrors && result.Artifacts.Count > 0;
        return result;
    }

    /// <summary>CREATE [OR REPLACE] FUNCTION / PROCEDURE / PACKAGE [BODY] / TYPE [BODY] / TRIGGER の名前と始まりの行。</summary>
    public static List<Unit> FindUnits(string code)
    {
        var list = new List<Unit>();
        var lines = code.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            if (CreateRegex().Match(lines[i]) is { Success: true } m)
            {
                var type = Regex.Replace(m.Groups["type"].Value.ToUpperInvariant(), @"\s+", " ");
                list.Add(new Unit(m.Groups["name"].Value.Trim('"').ToUpperInvariant(), type, i + 1));
            }
        }

        return list;
    }

    /// <summary>
    /// 無名ブロックを、行の位置を変えずにプロシージャの定義に書き換える（DECLARE を「CREATE OR REPLACE PROCEDURE LGL$LESSON IS」に置き換える。
    /// DECLARE が無ければ BEGIN の前に入れる）。最後の / は SQL*Plus への合図なので、そのまま残す。
    /// </summary>
    public static (string Text, int StartLine)? AsProcedure(string code)
    {
        var header = "CREATE OR REPLACE PROCEDURE " + TempProcedure + " AUTHID CURRENT_USER IS";
        var declare = DeclareRegex().Match(code);
        if (declare.Success)
        {
            var at = declare.Groups[1].Index;
            return (code[..at] + header + code[(at + declare.Groups[1].Length)..], LineOf(code, at));
        }

        var begin = BeginRegex().Match(code);
        if (!begin.Success)
        {
            return null;
        }

        var pos = begin.Groups[1].Index;
        return (code[..pos] + header + " " + code[pos..], LineOf(code, pos));
    }

    private static int LineOf(string text, int index) => text.AsSpan(0, index).Count('\n') + 1;

    /// <summary>SQL*Plus に渡すスクリプト。区切りの PROMPT で、コンパイル・調査・実行の出力を分ける。</summary>
    public static string BuildScript(string compileText, IReadOnlyList<Unit> units, string? runBlock, int optimizeLevel)
    {
        var names = units.Count == 0 ? "'-'" : string.Join(", ", units.Select(u => "'" + u.Name.Replace("'", "''", StringComparison.Ordinal) + "'").Distinct());
        var owner = "owner = '" + OracleRuntime.LessonSchema + "' AND object_name IN (" + names + ")";
        var sb = new StringBuilder();
        sb.AppendLine("SET DEFINE OFF");
        sb.AppendLine("SET SQLBLANKLINES ON");
        sb.AppendLine("SET LINESIZE 32767");
        sb.AppendLine("SET PAGESIZE 0");
        sb.AppendLine("SET TRIMOUT ON");
        sb.AppendLine("SET TAB OFF");
        sb.AppendLine("SET FEEDBACK ON");
        sb.AppendLine("ALTER SESSION SET CONTAINER = " + OracleRuntime.Pdb + ";");

        // コンテナーを切り替えると DBMS_OUTPUT の有効化が消えるので、切り替えた後で有効にする
        sb.AppendLine("SET SERVEROUTPUT ON SIZE UNLIMITED");
        sb.AppendLine("ALTER SESSION SET CURRENT_SCHEMA = " + OracleRuntime.LessonSchema + ";");
        sb.AppendLine("ALTER SESSION SET PLSCOPE_SETTINGS = 'IDENTIFIERS:ALL, STATEMENTS:ALL';");
        sb.AppendLine("ALTER SESSION SET PLSQL_WARNINGS = 'ENABLE:ALL';");
        sb.AppendLine("ALTER SESSION SET PLSQL_OPTIMIZE_LEVEL = " + optimizeLevel + ";");
        sb.AppendLine("PROMPT ##LGL:COMPILE");
        if (compileText.Length > 0)
        {
            sb.AppendLine(compileText.TrimEnd());
        }

        sb.AppendLine("SET FEEDBACK OFF");
        sb.AppendLine("PROMPT ##LGL:QUERY");
        sb.AppendLine($"SELECT 'OB|' || object_name || '|' || object_type || '|' || status FROM dba_objects WHERE {owner} ORDER BY object_id;");
        sb.AppendLine($"SELECT 'SZ|' || name || '|' || type || '|' || source_size || '|' || parsed_size || '|' || code_size || '|' || error_size FROM dba_object_size WHERE owner = '{OracleRuntime.LessonSchema}' AND name IN ({names});");
        sb.AppendLine($"SELECT 'ST|' || name || '|' || type || '|' || plsql_code_type || '|' || plsql_optimize_level || '|' || plscope_settings FROM dba_plsql_object_settings WHERE owner = '{OracleRuntime.LessonSchema}' AND name IN ({names});");
        sb.AppendLine($"SELECT 'ER|' || name || '|' || type || '|' || line || '|' || position || '|' || attribute || '|' || message_number || '|' || REPLACE(REPLACE(text, CHR(10), ' '), '|', '/') FROM dba_errors WHERE {owner.Replace("object_name", "name", StringComparison.Ordinal)} ORDER BY name, type, sequence;");
        sb.AppendLine($"SELECT 'ID|' || object_name || '|' || object_type || '|' || line || '|' || col || '|' || name || '|' || type || '|' || usage || '|' || usage_id || '|' || usage_context_id FROM dba_identifiers WHERE {owner} ORDER BY object_name, object_type, usage_id;");
        sb.AppendLine($"SELECT 'SQ|' || object_name || '|' || object_type || '|' || line || '|' || col || '|' || type || '|' || usage_id || '|' || usage_context_id || '|' || sql_id || '|' || REPLACE(REPLACE(SUBSTR(text, 1, 1000), CHR(10), ' '), '|', '/') FROM dba_statements WHERE {owner} ORDER BY object_name, object_type, usage_id;");
        sb.AppendLine($"SELECT 'DP|' || name || '|' || type || '|' || referenced_owner || '|' || referenced_name || '|' || referenced_type FROM dba_dependencies WHERE owner = '{OracleRuntime.LessonSchema}' AND name IN ({names}) AND (referenced_owner <> 'SYS' OR referenced_name = 'DBMS_OUTPUT') ORDER BY name, referenced_name;");
        sb.AppendLine("SET FEEDBACK ON");
        sb.AppendLine("PROMPT ##LGL:RUN");
        if (runBlock is not null)
        {
            sb.AppendLine("DROP PROCEDURE " + TempProcedure + ";");
            sb.AppendLine(runBlock.TrimEnd());
        }

        sb.AppendLine("PROMPT ##LGL:END");
        sb.AppendLine("EXIT");
        return sb.ToString();
    }

    /// <summary>SQL*Plus の出力を読み、生成物・エラー・木・実行結果に写す。</summary>
    public static void Apply(string output, IReadOnlyList<Unit> units, GenerationResult result)
    {
        var section = "";
        var compileLog = new List<string>();
        var runLog = new List<string>();
        var objects = new GeneratedArtifact
        {
            Title = "コンパイル結果（DBA_OBJECTS・DBA_OBJECT_SIZE・DBA_PLSQL_OBJECT_SETTINGS）",
            Kind = "Raw",
            Description = "保存されたプログラムと、その状態（VALID / INVALID）。PARSED_SIZE は構文解析した中間表現（DIANA）、CODE_SIZE は実行用のコード（m-code）の大きさ（バイト）。" +
                          "PLSQL_CODE_TYPE が INTERPRETED なら PL/SQL の仮想機械が解釈する m-code、NATIVE なら機械語。",
        };
        var identifiers = new GeneratedArtifact
        {
            Title = "PL/Scope の識別子（DBA_IDENTIFIERS）",
            Kind = "PLScope",
            Description = "コンパイラーが記録した、名前ごとの使われ方。DECLARATION（宣言）・DEFINITION（定義）・ASSIGNMENT（代入）・REFERENCE（参照）・CALL（呼び出し）。" +
                          "字下げは入れ子（USAGE_CONTEXT_ID）。",
        };
        var statements = new GeneratedArtifact
        {
            Title = "PL/Scope の SQL 文（DBA_STATEMENTS）",
            Kind = "PLScope",
            Description = "PL/SQL の中に書いた SQL 文を、コンパイラーが SQL エンジンに渡す形に変えたもの。変数は :B1 のような結合変数になり、キーワードは大文字にそろえられる。SQL_ID は共有 SQL 領域での識別子。",
        };
        var dependencies = new GeneratedArtifact
        {
            Title = "依存関係（DBA_DEPENDENCIES）",
            Kind = "Raw",
            Description = "このプログラムが何に依存しているか。依存先（表・ほかのプログラムの仕様部）が変わると、このプログラムは INVALID になり、次の実行で自動的に再コンパイルされる。",
        };

        int StartOf(string name, string type) =>
            units.FirstOrDefault(u => u.Name == name && u.Type == type)?.StartLine
            ?? units.FirstOrDefault(u => u.Name == name)?.StartLine ?? 1;

        var ids = new List<(string Obj, string Type, int Line, int Col, string Name, string Kind, string Usage, int Id, int Parent)>();
        var sqls = new List<(string Obj, string Type, int Line, int Col, string Kind, int Id, int Parent, string SqlId, string Text)>();
        // SQL*Plus は「…compilation warningsHelp: https://…」のように、メッセージと参考 URL を改行なしでつなげて出す
        output = GluedHelpRegex().Replace(output.Replace("\r\n", "\n", StringComparison.Ordinal), "\nHelp: ");
        foreach (var raw in output.Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.StartsWith("##LGL:", StringComparison.Ordinal))
            {
                section = line[6..];
                continue;
            }

            if (line.StartsWith("Session altered", StringComparison.Ordinal) || line.Length == 0 && section != "RUN")
            {
                continue;
            }

            switch (section)
            {
                case "COMPILE":
                    compileLog.Add(line);
                    break;
                case "RUN":
                    if (!line.StartsWith("Procedure dropped", StringComparison.Ordinal))
                    {
                        runLog.Add(line);
                    }

                    break;
                case "QUERY":
                {
                    var f = line.Split('|');
                    switch (f[0])
                    {
                        case "OB" when f.Length >= 4:
                            objects.Lines.Add(new GenLine($"{f[2],-13} {f[1],-20} {f[3]}", StartOf(f[1], f[2]), f[1]));
                            break;
                        case "SZ" when f.Length >= 7:
                            objects.Lines.Add(new GenLine($"  大きさ（バイト）: ソース {f[3]}・DIANA {f[4]}・コード {f[5]}・エラー {f[6]}", StartOf(f[1], f[2]), f[1]));
                            break;
                        case "ST" when f.Length >= 6:
                            objects.Lines.Add(new GenLine($"  設定: PLSQL_CODE_TYPE={f[3]}・PLSQL_OPTIMIZE_LEVEL={f[4]}・PLSCOPE_SETTINGS={f[5]}", StartOf(f[1], f[2]), f[1]));
                            break;
                        case "ER" when f.Length >= 8:
                        {
                            var srcLine = StartOf(f[1], f[2]) + int.Parse(f[3], System.Globalization.CultureInfo.InvariantCulture) - 1;
                            var severity = f[5] == "ERROR" ? "error" : "warning";
                            var code = (f[5] == "ERROR" ? "PLS-" : "PLW-") + f[6].PadLeft(5, '0');
                            result.Diagnostics.Add(new Diagnostic(severity, code, string.Join('|', f[7..]).Trim(), srcLine, int.Parse(f[4], System.Globalization.CultureInfo.InvariantCulture)));
                            break;
                        }

                        case "ID" when f.Length >= 10:
                            ids.Add((f[1], f[2], int.Parse(f[3], System.Globalization.CultureInfo.InvariantCulture), int.Parse(f[4], System.Globalization.CultureInfo.InvariantCulture),
                                f[5], f[6], f[7], int.Parse(f[8], System.Globalization.CultureInfo.InvariantCulture), int.Parse(f[9], System.Globalization.CultureInfo.InvariantCulture)));
                            break;
                        case "SQ" when f.Length >= 10:
                            sqls.Add((f[1], f[2], int.Parse(f[3], System.Globalization.CultureInfo.InvariantCulture), int.Parse(f[4], System.Globalization.CultureInfo.InvariantCulture),
                                f[5], int.Parse(f[6], System.Globalization.CultureInfo.InvariantCulture), int.Parse(f[7], System.Globalization.CultureInfo.InvariantCulture), f[8], string.Join('|', f[9..])));
                            break;
                        case "DP" when f.Length >= 6:
                            dependencies.Lines.Add(new GenLine($"{f[1]}（{f[2]}） → {f[3]}.{f[4]}（{f[5]}）", StartOf(f[1], f[2]), f[1]));
                            break;
                    }

                    break;
                }
            }
        }

        // 識別子と SQL 文を、入れ子（USAGE_CONTEXT_ID）の順に並べ、木にもする
        var tree = new TreeNode("Schema", OracleRuntime.LessonSchema, 1, Math.Max(1, units.Count == 0 ? 1 : units.Max(u => u.StartLine)));
        foreach (var group in ids.Select(i => (i.Obj, i.Type)).Concat(sqls.Select(s => (s.Obj, s.Type))).Distinct())
        {
            var start = StartOf(group.Obj, group.Type);
            var entries = ids.Where(i => i.Obj == group.Obj && i.Type == group.Type)
                .Select(i => (i.Id, i.Parent, Line: start + i.Line - 1, Col: i.Col, Kind: i.Kind, Label: $"{i.Name}  {i.Usage}", Text: $"{i.Kind,-12} {i.Name,-20} {i.Usage}", Sql: (string?)null))
                .Concat(sqls.Where(s => s.Obj == group.Obj && s.Type == group.Type)
                    .Select(s => (s.Id, s.Parent, Line: start + s.Line - 1, Col: s.Col, Kind: "SQL " + s.Kind, Label: s.Text.Length > 60 ? s.Text[..60] + "…" : s.Text, Text: $"SQL {s.Kind,-8} {s.Text}", Sql: (string?)s.SqlId)))
                .OrderBy(e => e.Id)
                .ToList();
            var byId = entries.ToDictionary(e => e.Id);
            int Depth(int id)
            {
                var d = 0;
                while (byId.TryGetValue(id, out var e) && e.Parent != 0 && d < 50)
                {
                    id = e.Parent;
                    d++;
                }

                return d;
            }

            var nodes = new Dictionary<int, TreeNode>();
            var unitNode = new TreeNode(group.Type, group.Obj, start, start);
            tree.Children.Add(unitNode);
            foreach (var e in entries)
            {
                var text = new string(' ', Depth(e.Id) * 2) + e.Text;
                if (e.Sql is null)
                {
                    identifiers.Lines.Add(new GenLine(text, e.Line, group.Obj));
                }
                else
                {
                    statements.Lines.Add(new GenLine($"{e.Line,3} 行  {e.Text}" + (e.Sql.Length > 0 ? $"  （SQL_ID {e.Sql}）" : ""), e.Line, group.Obj));
                }

                var node = new TreeNode(e.Kind, e.Label, e.Line, e.Line);
                nodes[e.Id] = node;
                (nodes.TryGetValue(e.Parent, out var parent) ? parent : unitNode).Children.Add(node);
                unitNode.EndLine = Math.Max(unitNode.EndLine, e.Line);
            }
        }

        foreach (var artifact in new[] { identifiers, statements, objects, dependencies })
        {
            if (artifact.Lines.Count > 0)
            {
                result.Artifacts.Add(artifact);
            }
        }

        if (tree.Children.Count > 0)
        {
            tree.EndLine = tree.Children.Max(c => c.EndLine);
            result.Tree = tree;
            result.TreeSource = "PL/SQL コンパイラーが記録した宣言と参照の入れ子（PL/Scope の USAGE_CONTEXT_ID）。構文木そのもの（DIANA）は外から読めないため";
        }

        foreach (var id in ids.Where(i => i.Usage == "DECLARATION" && i.Name != TempProcedure))
        {
            result.SemanticFacts.Add($"{StartOf(id.Obj, id.Type) + id.Line - 1} 行: {id.Kind} {id.Name}（{id.Obj} の中）");
        }

        // SQL*Plus が出す「LINE/COL ERROR」の表の代わりに DBA_ERRORS を使う。ORA- で止まったときはそのまま見せる
        // 「SP2-0806: Function created with compilation warnings」などは、DBA_ERRORS で読んだ警告・エラーの知らせなので除く
        if (compileLog.Concat(runLog).FirstOrDefault(l => l.Contains("ORA-", StringComparison.Ordinal)
                || (l.StartsWith("SP2-", StringComparison.Ordinal) && !l.Contains("created with compilation", StringComparison.Ordinal))) is { } fatal
            && !result.Diagnostics.Any(d => d.Severity == "error"))
        {
            result.Diagnostics.Add(new Diagnostic("error", fatal.Split(':')[0], fatal, ErrorLineRegex().Match(string.Join('\n', runLog)) is { Success: true } m ? int.Parse(m.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) : 1, 1));
        }

        var runText = string.Join('\n', (runLog.Count > 0 ? runLog : compileLog).SkipWhile(l => l.Length == 0)).TrimEnd();
        result.RunOutput = GeneratorUtil.Clip(runText.Length > 0 ? runText : string.Join('\n', compileLog).Trim());
        result.RunExitCode = result.HasErrors ? 1 : 0;
    }

    [GeneratedRegex(@"^\s*CREATE\s+(?:OR\s+REPLACE\s+)?(?:(?:NON)?EDITIONABLE\s+)?(?<type>PACKAGE\s+BODY|TYPE\s+BODY|PACKAGE|TYPE|FUNCTION|PROCEDURE|TRIGGER)\s+(?:\w+\.)?(?<name>""[^""]+""|\w+)", RegexOptions.IgnoreCase)]
    private static partial Regex CreateRegex();

    [GeneratedRegex(@"(?im)^[ \t]*(DECLARE)\b")]
    private static partial Regex DeclareRegex();

    [GeneratedRegex(@"(?im)^[ \t]*(BEGIN)\b")]
    private static partial Regex BeginRegex();

    [GeneratedRegex(@"line (\d+)")]
    private static partial Regex ErrorLineRegex();

    [GeneratedRegex(@"(?<=\S)Help: (?=https://)")]
    private static partial Regex GluedHelpRegex();
}
