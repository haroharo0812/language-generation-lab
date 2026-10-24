using System.Text.Json;
using LangGenLab.Core.Models;
using Microsoft.Data.SqlClient;

namespace LangGenLab.Core.Data;

/// <summary>定義（字句・版・機能）と、取得・差分・反映・履歴の読み書き。</summary>
public sealed class DefinitionRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    private readonly SqlDatabase _db;

    public DefinitionRepository(SqlDatabase db)
    {
        _db = db;
    }

    // ───────────── 定義を読む ─────────────

    public List<SpecItem> GetItems(string langCode)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            "SELECT item_id, lang_code, category, term, summary, doc_url, source_code, first_seen_at, updated_at FROM dbo.m_spec_item WHERE lang_code = @lang ORDER BY category, term")
            .With("@lang", langCode);
        using var reader = command.ExecuteReader();
        var list = new List<SpecItem>();
        while (reader.Read())
        {
            list.Add(new SpecItem(reader.Long("item_id"), reader.Str("lang_code"), reader.Str("category"), reader.Str("term"), reader.Str("summary"),
                reader.Str("doc_url"), reader.Str("source_code"), reader.Date("first_seen_at") ?? default, reader.Date("updated_at") ?? default));
        }

        return list;
    }

    public List<VersionInfo> GetVersions(string langCode)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            "SELECT lang_code, version_name, released_on, channel, detail, doc_url, source_code FROM dbo.m_version WHERE lang_code = @lang")
            .With("@lang", langCode);
        using var reader = command.ExecuteReader();
        var list = new List<VersionInfo>();
        while (reader.Read())
        {
            var detail = reader.Str("detail");
            var channel = reader.Str("channel");
            list.Add(new VersionInfo(reader.Str("lang_code"), reader.Str("version_name"), reader.Date("released_on"),
                string.IsNullOrEmpty(channel) ? "" : channel, reader.Str("doc_url"), reader.Str("source_code")) { Detail = detail });
        }

        return VersionOrder.Sort(list);
    }

    public List<FeatureInfo> GetFeatures(string langCode)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            "SELECT lang_code, version_name, title, summary, doc_url, source_code FROM dbo.m_feature WHERE lang_code = @lang ORDER BY feature_id")
            .With("@lang", langCode);
        using var reader = command.ExecuteReader();
        var list = new List<FeatureInfo>();
        while (reader.Read())
        {
            list.Add(new FeatureInfo(reader.Str("lang_code"), reader.Str("version_name"), reader.Str("title"), reader.Str("doc_url"), reader.Str("source_code"))
            {
                Summary = reader.Str("summary"),
            });
        }

        return list;
    }

    /// <summary>言語ごと・区分ごとの件数（構造図・全体図に出す）。</summary>
    public Dictionary<string, Dictionary<string, int>> GetItemCounts()
    {
        using var connection = _db.Open();
        using var command = connection.Command("SELECT lang_code, category, COUNT(*) AS n FROM dbo.m_spec_item GROUP BY lang_code, category");
        using var reader = command.ExecuteReader();
        var result = new Dictionary<string, Dictionary<string, int>>(StringComparer.Ordinal);
        while (reader.Read())
        {
            var lang = reader.Str("lang_code");
            if (!result.TryGetValue(lang, out var map))
            {
                map = new Dictionary<string, int>(StringComparer.Ordinal);
                result[lang] = map;
            }

            map[reader.Str("category")] = reader.Int("n");
        }

        return result;
    }

    /// <summary>その取得元のものとして DB に入っている定義（差分を取る相手）。</summary>
    public List<SpecRecord> GetSourceSnapshot(string sourceCode)
    {
        using var connection = _db.Open();
        var list = new List<SpecRecord>();
        using (var command = connection.Command("SELECT lang_code, category, term, summary, doc_url FROM dbo.m_spec_item WHERE source_code = @s").With("@s", sourceCode))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                list.Add(new SpecRecord
                {
                    Kind = RecordKind.Item, LangCode = reader.Str("lang_code"), Category = reader.Str("category"), Key = reader.Str("term"),
                    Value = reader.Str("summary"), DocUrl = reader.Str("doc_url"),
                });
            }
        }

        using (var command = connection.Command("SELECT lang_code, version_name, released_on, channel, detail, doc_url FROM dbo.m_version WHERE source_code = @s").With("@s", sourceCode))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                list.Add(new SpecRecord
                {
                    Kind = RecordKind.Version, LangCode = reader.Str("lang_code"), Key = reader.Str("version_name"),
                    Value = Sources.TextTools.DateText(reader.Date("released_on")), Channel = reader.Str("channel"), Detail = reader.Str("detail"),
                    DocUrl = reader.Str("doc_url"),
                });
            }
        }

        using (var command = connection.Command("SELECT lang_code, version_name, title, summary, doc_url FROM dbo.m_feature WHERE source_code = @s").With("@s", sourceCode))
        using (var reader = command.ExecuteReader())
        {
            while (reader.Read())
            {
                list.Add(new SpecRecord
                {
                    Kind = RecordKind.Feature, LangCode = reader.Str("lang_code"), Category = reader.Str("version_name"), Key = reader.Str("title"),
                    Value = reader.Str("summary"), DocUrl = reader.Str("doc_url"),
                });
            }
        }

        return list;
    }

    // ───────────── 取得の記録 ─────────────

    public long CreateRun(string triggeredBy, int sourceCount)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            "INSERT INTO dbo.t_fetch_run (started_at, triggered_by, source_count) OUTPUT INSERTED.run_id VALUES (@at, @by, @n)")
            .With("@at", DateTime.Now).With("@by", triggeredBy).With("@n", sourceCount);
        return Convert.ToInt64(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
    }

    public void FinishRun(long runId, int ok, int fail, int diffCount, string note)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            "UPDATE dbo.t_fetch_run SET finished_at = @at, ok_count = @ok, fail_count = @ng, diff_count = @df, note = @note WHERE run_id = @id")
            .With("@at", DateTime.Now).With("@ok", ok).With("@ng", fail).With("@df", diffCount).With("@note", note).With("@id", runId);
        command.ExecuteNonQuery();
    }

    public string GetLastSha(string sourceCode)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            "SELECT TOP 1 sha256 FROM dbo.t_fetch_result WHERE source_code = @s AND success = 1 ORDER BY run_id DESC").With("@s", sourceCode);
        return command.ExecuteScalar() as string ?? "";
    }

    public void SaveResult(FetchResult result)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            """
            INSERT INTO dbo.t_fetch_result (run_id, source_code, success, http_status, bytes, sha256, item_count, elapsed_ms, message, content_changed, fetched_at)
            VALUES (@run, @s, @ok, @http, @bytes, @sha, @n, @ms, @msg, @changed, @at)
            """)
            .With("@run", result.RunId).With("@s", result.SourceCode).With("@ok", result.Success).With("@http", result.HttpStatus)
            .With("@bytes", result.Bytes).With("@sha", (result.Sha256 ?? "").PadRight(64)[..64]).With("@n", result.ItemCount)
            .With("@ms", result.ElapsedMs).With("@msg", Truncate(result.Message, 1000)).With("@changed", result.ContentChanged)
            .With("@at", result.FetchedAt == default ? DateTime.Now : result.FetchedAt);
        command.ExecuteNonQuery();
    }

    public void SaveDiffs(long runId, IEnumerable<DiffEntry> diffs)
    {
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        foreach (var d in diffs)
        {
            using var command = connection.Command(
                """
                INSERT INTO dbo.t_diff (run_id, source_code, lang_code, record_kind, change_type, category, item_key, old_category, old_value, new_value, payload_json, blocked_reason)
                VALUES (@run, @s, @lang, @kind, @type, @cat, @key, @oldcat, @old, @new, @payload, @blocked)
                """, transaction)
                .With("@run", runId).With("@s", d.SourceCode).With("@lang", d.LangCode).With("@kind", d.Kind.ToString())
                .With("@type", d.ChangeType).With("@cat", Truncate(d.Category, 50)).With("@key", Truncate(d.Key, 300))
                .With("@oldcat", Truncate(d.OldCategory, 50)).With("@old", Truncate(d.OldValue, 1000)).With("@new", Truncate(d.NewValue, 1000))
                .With("@payload", d.NewRecord is null ? "" : JsonSerializer.Serialize(d.NewRecord, JsonOptions))
                .With("@blocked", Truncate(d.BlockedReason, 500));
            command.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public List<FetchRun> GetRuns(int limit = 50)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            "SELECT TOP (@n) run_id, started_at, finished_at, triggered_by, source_count, ok_count, fail_count, diff_count, applied_count, note FROM dbo.t_fetch_run ORDER BY run_id DESC")
            .With("@n", limit);
        using var reader = command.ExecuteReader();
        var list = new List<FetchRun>();
        while (reader.Read())
        {
            list.Add(new FetchRun(reader.Long("run_id"), reader.Date("started_at") ?? default, reader.Date("finished_at"), reader.Str("triggered_by"),
                reader.Int("source_count"), reader.Int("ok_count"), reader.Int("fail_count"), reader.Int("diff_count"), reader.Int("applied_count"), reader.Str("note")));
        }

        return list;
    }

    public List<FetchResult> GetResults(long runId)
    {
        using var connection = _db.Open();
        using var command = connection.Command("SELECT * FROM dbo.t_fetch_result WHERE run_id = @run ORDER BY source_code").With("@run", runId);
        using var reader = command.ExecuteReader();
        var list = new List<FetchResult>();
        while (reader.Read())
        {
            list.Add(ReadResult(reader));
        }

        return list;
    }

    public List<DiffEntry> GetDiffs(long runId)
    {
        using var connection = _db.Open();
        using var command = connection.Command("SELECT * FROM dbo.t_diff WHERE run_id = @run ORDER BY diff_id").With("@run", runId);
        using var reader = command.ExecuteReader();
        var list = new List<DiffEntry>();
        while (reader.Read())
        {
            list.Add(ReadDiff(reader));
        }

        return list;
    }

    public long? GetLatestRunId()
    {
        using var connection = _db.Open();
        using var command = connection.Command("SELECT MAX(run_id) FROM dbo.t_fetch_run");
        return command.ExecuteScalar() is long id ? id : null;
    }

    /// <summary>取得元ごとの状態（直近の取得結果つき）。</summary>
    public List<SourceStatus> GetSourceStatuses()
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            """
            SELECT s.source_code, s.lang_code, s.title, s.home_url, s.kind_label, s.enabled,
                   r.fetched_at, r.success, r.item_count, r.message, r.sha256
            FROM dbo.m_source s
            OUTER APPLY (SELECT TOP 1 * FROM dbo.t_fetch_result x WHERE x.source_code = s.source_code ORDER BY x.run_id DESC) r
            """);
        using var reader = command.ExecuteReader();
        var list = new List<SourceStatus>();
        while (reader.Read())
        {
            list.Add(new SourceStatus(reader.Str("source_code"), reader.Str("lang_code"), reader.Str("title"), reader.Str("home_url"), reader.Str("kind_label"),
                reader.Bool("enabled"), reader.Date("fetched_at"), reader["success"] is DBNull ? null : reader.Bool("success"), reader.Int("item_count"),
                reader.Str("message"), reader.Str("sha256").Trim()));
        }

        return list;
    }

    // ───────────── 反映 ─────────────

    /// <summary>選んだ差分を定義に反映し、更新履歴に記録する。反映済み・反映を止めている差分は飛ばす。戻り値は反映した件数。</summary>
    public int Apply(IEnumerable<long> diffIds, string changedBy)
    {
        var ids = diffIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return 0;
        }

        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        var applied = 0;
        var now = DateTime.Now;
        var runs = new Dictionary<long, int>();
        foreach (var id in ids)
        {
            DiffEntry? diff;
            using (var read = connection.Command("SELECT * FROM dbo.t_diff WITH (UPDLOCK) WHERE diff_id = @id", transaction).With("@id", id))
            using (var reader = read.ExecuteReader())
            {
                diff = reader.Read() ? ReadDiff(reader) : null;
            }

            if (diff is null || diff.Applied || diff.BlockedReason.Length > 0)
            {
                continue;
            }

            ApplyOne(connection, transaction, diff, now);

            using (var history = connection.Command(
                """
                INSERT INTO dbo.t_change_history (changed_at, run_id, lang_code, record_kind, change_type, category, item_key, old_value, new_value, source_code, changed_by)
                VALUES (@at, @run, @lang, @kind, @type, @cat, @key, @old, @new, @s, @by)
                """, transaction))
            {
                history.With("@at", now).With("@run", diff.RunId).With("@lang", diff.LangCode).With("@kind", diff.Kind.ToString())
                    .With("@type", diff.ChangeType).With("@cat", diff.ChangeType == Models.ChangeType.Moved ? diff.OldCategory + " → " + diff.Category : diff.Category)
                    .With("@key", diff.Key).With("@old", diff.OldValue).With("@new", diff.NewValue).With("@s", diff.SourceCode).With("@by", changedBy)
                    .ExecuteNonQuery();
            }

            using (var mark = connection.Command("UPDATE dbo.t_diff SET applied = 1, applied_at = @at WHERE diff_id = @id", transaction))
            {
                mark.With("@at", now).With("@id", id).ExecuteNonQuery();
            }

            runs[diff.RunId] = runs.GetValueOrDefault(diff.RunId) + 1;
            applied++;
        }

        foreach (var (run, count) in runs)
        {
            using var update = connection.Command("UPDATE dbo.t_fetch_run SET applied_count = applied_count + @n WHERE run_id = @run", transaction);
            update.With("@n", count).With("@run", run).ExecuteNonQuery();
        }

        transaction.Commit();
        return applied;
    }

    private static void ApplyOne(SqlConnection connection, SqlTransaction transaction, DiffEntry diff, DateTime now)
    {
        var record = diff.NewRecord;
        switch (diff.Kind, diff.ChangeType)
        {
            case (RecordKind.Item, Models.ChangeType.Added):
            case (RecordKind.Item, Models.ChangeType.Changed):
                UpsertItem(connection, transaction, record!, diff.SourceCode, now);
                break;
            case (RecordKind.Item, Models.ChangeType.Moved):
                Exec(connection, transaction, "DELETE FROM dbo.m_spec_item WHERE lang_code = @lang AND category = @cat AND term = @key",
                    ("@lang", diff.LangCode), ("@cat", diff.OldCategory), ("@key", diff.Key));
                UpsertItem(connection, transaction, record!, diff.SourceCode, now);
                break;
            case (RecordKind.Item, Models.ChangeType.Removed):
                Exec(connection, transaction, "DELETE FROM dbo.m_spec_item WHERE lang_code = @lang AND category = @cat AND term = @key",
                    ("@lang", diff.LangCode), ("@cat", diff.OldCategory), ("@key", diff.Key));
                break;
            case (RecordKind.Version, Models.ChangeType.Added):
            case (RecordKind.Version, Models.ChangeType.Changed):
                UpsertVersion(connection, transaction, record!, diff.SourceCode, now);
                break;
            case (RecordKind.Version, Models.ChangeType.Removed):
                Exec(connection, transaction, "DELETE FROM dbo.m_version WHERE lang_code = @lang AND version_name = @key", ("@lang", diff.LangCode), ("@key", diff.Key));
                break;
            case (RecordKind.Feature, Models.ChangeType.Added):
                InsertFeature(connection, transaction, record!, diff.SourceCode, now);
                break;
            case (RecordKind.Feature, Models.ChangeType.Changed):
                Exec(connection, transaction, "UPDATE dbo.m_feature SET summary = @sum, doc_url = @url WHERE lang_code = @lang AND version_name = @ver AND title = @key",
                    ("@sum", Truncate(record!.Value, 300)), ("@url", Truncate(record.DocUrl, 500)), ("@lang", diff.LangCode), ("@ver", diff.Category), ("@key", diff.Key));
                break;
            case (RecordKind.Feature, Models.ChangeType.Removed):
                Exec(connection, transaction, "DELETE FROM dbo.m_feature WHERE lang_code = @lang AND version_name = @ver AND title = @key",
                    ("@lang", diff.LangCode), ("@ver", diff.Category), ("@key", diff.Key));
                break;
        }
    }

    internal static void UpsertItem(SqlConnection connection, SqlTransaction? transaction, SpecRecord r, string source, DateTime now) =>
        Exec(connection, transaction,
            """
            MERGE dbo.m_spec_item AS t
            USING (SELECT @lang AS lang_code, @cat AS category, @term AS term) AS s
              ON t.lang_code = s.lang_code AND t.category = s.category AND t.term = s.term
            WHEN MATCHED THEN UPDATE SET summary = @sum, doc_url = @url, source_code = @src, updated_at = @now
            WHEN NOT MATCHED THEN INSERT (lang_code, category, term, summary, doc_url, source_code, first_seen_at, updated_at)
                 VALUES (@lang, @cat, @term, @sum, @url, @src, @now, @now);
            """,
            ("@lang", r.LangCode), ("@cat", r.Category), ("@term", Truncate(r.Key, 100)), ("@sum", Truncate(r.Value, 1000)),
            ("@url", Truncate(r.DocUrl, 500)), ("@src", source), ("@now", now));

    internal static void UpsertVersion(SqlConnection connection, SqlTransaction? transaction, SpecRecord r, string source, DateTime now) =>
        Exec(connection, transaction,
            """
            MERGE dbo.m_version AS t
            USING (SELECT @lang AS lang_code, @ver AS version_name) AS s
              ON t.lang_code = s.lang_code AND t.version_name = s.version_name
            WHEN MATCHED THEN UPDATE SET released_on = @date, channel = @ch, detail = @detail, doc_url = @url, source_code = @src, updated_at = @now
            WHEN NOT MATCHED THEN INSERT (lang_code, version_name, released_on, channel, detail, doc_url, source_code, first_seen_at, updated_at)
                 VALUES (@lang, @ver, @date, @ch, @detail, @url, @src, @now, @now);
            """,
            ("@lang", r.LangCode), ("@ver", Truncate(r.Key, 50)), ("@date", (object?)Sources.TextTools.ParseLooseDate(r.Value) ?? DBNull.Value),
            ("@ch", Truncate(r.Channel, 30)), ("@detail", Truncate(r.Detail, 300)), ("@url", Truncate(r.DocUrl, 500)), ("@src", source), ("@now", now));

    internal static void InsertFeature(SqlConnection connection, SqlTransaction? transaction, SpecRecord r, string source, DateTime now) =>
        Exec(connection, transaction,
            """
            IF NOT EXISTS (SELECT 1 FROM dbo.m_feature WHERE lang_code = @lang AND version_name = @ver AND title = @title)
            INSERT INTO dbo.m_feature (lang_code, version_name, title, summary, doc_url, source_code, first_seen_at)
            VALUES (@lang, @ver, @title, @sum, @url, @src, @now);
            """,
            ("@lang", r.LangCode), ("@ver", Truncate(r.Category, 50)), ("@title", Truncate(r.Key, 300)), ("@sum", Truncate(r.Value, 300)),
            ("@url", Truncate(r.DocUrl, 500)), ("@src", source), ("@now", now));

    private static void Exec(SqlConnection connection, SqlTransaction? transaction, string sql, params (string Name, object? Value)[] args)
    {
        using var command = connection.Command(sql, transaction);
        foreach (var (name, value) in args)
        {
            command.With(name, value);
        }

        command.ExecuteNonQuery();
    }

    // ───────────── 同梱の初期定義 ─────────────

    public bool HasAnyDefinitions()
    {
        using var connection = _db.Open();
        using var command = connection.Command("SELECT (SELECT COUNT(*) FROM dbo.m_spec_item) + (SELECT COUNT(*) FROM dbo.m_version)");
        return Convert.ToInt32(command.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture) > 0;
    }

    /// <summary>
    /// 同梱の初期定義（公式から取得した実物を保存したもの）を DB に入れる。
    /// 履歴には取得元ごとに 1 行、「初期登録」として件数と取得日を残す。
    /// </summary>
    public void ImportSeed(Seed.SeedFile seed, string changedBy)
    {
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        var now = DateTime.Now;

        // 空の DB に入れるので、1 件ずつではなく SqlBulkCopy でまとめて入れる（低スペックの PC でも初回起動を数秒にする）
        var items = new System.Data.DataTable();
        foreach (var column in new[] { "lang_code", "category", "term", "summary", "doc_url", "source_code" })
        {
            items.Columns.Add(column, typeof(string));
        }

        items.Columns.Add("first_seen_at", typeof(DateTime));
        items.Columns.Add("updated_at", typeof(DateTime));
        var versions = new System.Data.DataTable();
        foreach (var column in new[] { "lang_code", "version_name" })
        {
            versions.Columns.Add(column, typeof(string));
        }

        versions.Columns.Add("released_on", typeof(DateTime));
        foreach (var column in new[] { "channel", "detail", "doc_url", "source_code" })
        {
            versions.Columns.Add(column, typeof(string));
        }

        versions.Columns.Add("first_seen_at", typeof(DateTime));
        versions.Columns.Add("updated_at", typeof(DateTime));
        var features = new System.Data.DataTable();
        foreach (var column in new[] { "lang_code", "version_name", "title", "summary", "doc_url", "source_code" })
        {
            features.Columns.Add(column, typeof(string));
        }

        features.Columns.Add("first_seen_at", typeof(DateTime));

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var r in seed.Records)
        {
            var record = r.ToRecord();
            if (!seen.Add(record.Kind + "|" + record.Identity))
            {
                continue;
            }

            switch (record.Kind)
            {
                case RecordKind.Item:
                    items.Rows.Add(record.LangCode, record.Category, Truncate(record.Key, 100), Truncate(record.Value, 1000), Truncate(record.DocUrl, 500), r.Source, now, now);
                    break;
                case RecordKind.Version:
                    versions.Rows.Add(record.LangCode, Truncate(record.Key, 50), (object?)Sources.TextTools.ParseLooseDate(record.Value) ?? DBNull.Value,
                        Truncate(record.Channel, 30), Truncate(record.Detail, 300), Truncate(record.DocUrl, 500), r.Source, now, now);
                    break;
                default:
                    features.Rows.Add(record.LangCode, Truncate(record.Category, 50), Truncate(record.Key, 300), Truncate(record.Value, 300), Truncate(record.DocUrl, 500), r.Source, now);
                    break;
            }
        }

        BulkInsert(connection, transaction, "dbo.m_spec_item", items);
        BulkInsert(connection, transaction, "dbo.m_version", versions);
        BulkInsert(connection, transaction, "dbo.m_feature", features);

        foreach (var group in seed.Records.GroupBy(r => r.Source))
        {
            var first = group.First();
            Exec(connection, transaction,
                """
                INSERT INTO dbo.t_change_history (changed_at, run_id, lang_code, record_kind, change_type, category, item_key, old_value, new_value, source_code, changed_by)
                VALUES (@at, NULL, @lang, @kind, @type, N'', @key, N'', @new, @s, @by)
                """,
                ("@at", now), ("@lang", first.Lang), ("@kind", "Item"), ("@type", Models.ChangeType.Initial),
                ("@key", $"同梱の初期定義（{seed.FetchedAt:yyyy-MM-dd} に公式から取得）"),
                ("@new", $"{group.Count()} 件（字句 {group.Count(x => x.Kind == "Item")}・版 {group.Count(x => x.Kind == "Version")}・機能 {group.Count(x => x.Kind == "Feature")}）"),
                ("@s", group.Key), ("@by", changedBy));
        }

        transaction.Commit();
    }

    private static void BulkInsert(SqlConnection connection, SqlTransaction transaction, string table, System.Data.DataTable rows)
    {
        if (rows.Rows.Count == 0)
        {
            return;
        }

        using var bulk = new SqlBulkCopy(connection, SqlBulkCopyOptions.CheckConstraints, transaction) { DestinationTableName = table, BatchSize = 2000 };
        foreach (System.Data.DataColumn column in rows.Columns)
        {
            bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
        }

        bulk.WriteToServer(rows);
    }

    // ───────────── 履歴・まとめ ─────────────

    public List<HistoryEntry> GetHistory(string? langCode = null, int limit = 2000)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            "SELECT TOP (@n) * FROM dbo.t_change_history WHERE (@lang IS NULL OR lang_code = @lang) ORDER BY history_id DESC")
            .With("@n", limit).With("@lang", langCode);
        using var reader = command.ExecuteReader();
        var list = new List<HistoryEntry>();
        while (reader.Read())
        {
            list.Add(new HistoryEntry(reader.Long("history_id"), reader.Date("changed_at") ?? default, reader["run_id"] is DBNull ? null : reader.Long("run_id"),
                reader.Str("lang_code"), Enum.Parse<RecordKind>(reader.Str("record_kind")), reader.Str("change_type"), reader.Str("category"), reader.Str("item_key"),
                reader.Str("old_value"), reader.Str("new_value"), reader.Str("source_code"), reader.Str("changed_by")));
        }

        return list;
    }

    public DefinitionSummary GetSummary()
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            """
            SELECT
              (SELECT COUNT(DISTINCT lang_code) FROM dbo.m_spec_item) AS langs,
              (SELECT COUNT(*) FROM dbo.m_spec_item) AS items,
              (SELECT COUNT(*) FROM dbo.m_version) AS versions,
              (SELECT COUNT(*) FROM dbo.m_feature) AS features,
              (SELECT COUNT(*) FROM dbo.m_source) AS sources,
              (SELECT MAX(started_at) FROM dbo.t_fetch_run) AS last_fetch,
              (SELECT MAX(changed_at) FROM dbo.t_change_history) AS last_apply,
              (SELECT COUNT(*) FROM dbo.t_diff WHERE applied = 0 AND blocked_reason = N'' AND run_id = (SELECT MAX(run_id) FROM dbo.t_fetch_run)) AS pending,
              (SELECT TOP 1 fail_count FROM dbo.t_fetch_run ORDER BY run_id DESC) AS last_fail,
              (SELECT meta_value FROM dbo.m_meta WHERE meta_key = 'seed_label') AS seed
            """);
        using var reader = command.ExecuteReader();
        reader.Read();
        return new DefinitionSummary(reader.Int("langs"), reader.Int("items"), reader.Int("versions"), reader.Int("features"), reader.Int("sources"),
            reader.Date("last_fetch"), reader.Date("last_apply"), reader.Int("pending"), reader.Int("last_fail"), reader.Str("seed"));
    }

    private static FetchResult ReadResult(SqlDataReader reader) => new()
    {
        RunId = reader.Long("run_id"),
        SourceCode = reader.Str("source_code"),
        Success = reader.Bool("success"),
        HttpStatus = reader.Int("http_status"),
        Bytes = reader.Long("bytes"),
        Sha256 = reader.Str("sha256").Trim(),
        ItemCount = reader.Int("item_count"),
        ElapsedMs = reader.Long("elapsed_ms"),
        Message = reader.Str("message"),
        ContentChanged = reader.Bool("content_changed"),
        FetchedAt = reader.Date("fetched_at") ?? default,
    };

    private static DiffEntry ReadDiff(SqlDataReader reader)
    {
        var payload = reader.Str("payload_json");
        return new DiffEntry
        {
            Id = reader.Long("diff_id"),
            RunId = reader.Long("run_id"),
            SourceCode = reader.Str("source_code"),
            LangCode = reader.Str("lang_code"),
            Kind = Enum.Parse<RecordKind>(reader.Str("record_kind")),
            ChangeType = reader.Str("change_type"),
            Category = reader.Str("category"),
            OldCategory = reader.Str("old_category"),
            Key = reader.Str("item_key"),
            OldValue = reader.Str("old_value"),
            NewValue = reader.Str("new_value"),
            NewRecord = payload.Length == 0 ? null : JsonSerializer.Deserialize<SpecRecord>(payload, JsonOptions),
            BlockedReason = reader.Str("blocked_reason"),
            Applied = reader.Bool("applied"),
            AppliedAt = reader.Date("applied_at"),
        };
    }

    internal static string Truncate(string? text, int max) => string.IsNullOrEmpty(text) ? "" : text.Length <= max ? text : text[..max];
}
