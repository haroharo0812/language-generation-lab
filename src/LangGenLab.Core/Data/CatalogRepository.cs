using System.Text.Json;
using LangGenLab.Core.Models;
using LangGenLab.Core.Sources;

namespace LangGenLab.Core.Data;

/// <summary>言語・生成の段・レッスン・取得元の一覧（アプリに同梱した説明）を DB に入れ、読み出す。生成のキャッシュもここ。</summary>
public sealed class CatalogRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private readonly SqlDatabase _db;

    public CatalogRepository(SqlDatabase db)
    {
        _db = db;
    }

    public string? GetMeta(string key)
    {
        using var connection = _db.Open();
        using var command = connection.Command("SELECT meta_value FROM dbo.m_meta WHERE meta_key = @k").With("@k", key);
        return command.ExecuteScalar() as string;
    }

    public void SetMeta(string key, string value)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            "MERGE dbo.m_meta AS t USING (SELECT @k AS meta_key) AS s ON t.meta_key = s.meta_key " +
            "WHEN MATCHED THEN UPDATE SET meta_value = @v WHEN NOT MATCHED THEN INSERT (meta_key, meta_value) VALUES (@k, @v);")
            .With("@k", key).With("@v", value);
        command.ExecuteNonQuery();
    }

    /// <summary>言語と生成の段を DB に書く（アプリの版が上がって説明が変わったときに入れ替わるよう、毎回書き直す）。</summary>
    public void SyncLanguages(IEnumerable<LanguageInfo> languages)
    {
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        using (var clear = connection.Command("DELETE FROM dbo.m_pipeline_stage; DELETE FROM dbo.m_language;", transaction))
        {
            clear.ExecuteNonQuery();
        }

        foreach (var lang in languages)
        {
            using (var command = connection.Command(
                """
                INSERT INTO dbo.m_language (lang_code, lang_name, vendor, provider, summary, paradigm, typing, generated_form, runtime_text, runtime_group, official_home, sort_order)
                VALUES (@code, @name, @vendor, @provider, @summary, @paradigm, @typing, @gen, @runtime, @group, @home, @sort)
                """, transaction))
            {
                command.With("@code", lang.Code).With("@name", lang.Name).With("@vendor", lang.Vendor.ToString()).With("@provider", lang.Provider)
                    .With("@summary", lang.Summary).With("@paradigm", lang.Paradigm).With("@typing", lang.Typing).With("@gen", lang.GeneratedForm)
                    .With("@runtime", lang.Runtime).With("@group", lang.RuntimeGroup).With("@home", lang.OfficialHome).With("@sort", lang.SortOrder)
                    .ExecuteNonQuery();
            }

            var seq = 0;
            foreach (var stage in lang.Pipeline)
            {
                using var command = connection.Command(
                    """
                    INSERT INTO dbo.m_pipeline_stage (lang_code, seq, stage_key, stage_name, input_text, output_text, detail, view_kind)
                    VALUES (@code, @seq, @key, @name, @in, @out, @detail, @view)
                    """, transaction);
                command.With("@code", lang.Code).With("@seq", ++seq).With("@key", stage.Key).With("@name", stage.Name).With("@in", stage.Input)
                    .With("@out", stage.Output).With("@detail", stage.Detail).With("@view", stage.View.ToString()).ExecuteNonQuery();
            }
        }

        transaction.Commit();
    }

    /// <summary>取得元の一覧を DB に書く。有効・無効の設定は残す。</summary>
    public void SyncSources(IEnumerable<SourceDefinition> sources)
    {
        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        var codes = new List<string>();
        foreach (var source in sources)
        {
            codes.Add(source.Code);
            using var command = connection.Command(
                """
                MERGE dbo.m_source AS t USING (SELECT @code AS source_code) AS s ON t.source_code = s.source_code
                WHEN MATCHED THEN UPDATE SET lang_code = @lang, kind_label = @kind, title = @title, home_url = @home
                WHEN NOT MATCHED THEN INSERT (source_code, lang_code, kind_label, title, home_url) VALUES (@code, @lang, @kind, @title, @home);
                """, transaction);
            command.With("@code", source.Code).With("@lang", source.LangCode).With("@kind", source.KindLabel).With("@title", source.Title)
                .With("@home", source.HomeUrl).ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void SetSourceEnabled(string sourceCode, bool enabled)
    {
        using var connection = _db.Open();
        using var command = connection.Command("UPDATE dbo.m_source SET enabled = @e WHERE source_code = @s").With("@e", enabled).With("@s", sourceCode);
        command.ExecuteNonQuery();
    }

    /// <summary>
    /// レッスンを DB に入れる。版（catalogVersion）が DB の記録と同じなら何もしない
    /// （DB 側のレッスンが正。アプリを更新してレッスンが増えたときだけ入れ替える）。
    /// </summary>
    public bool SyncLessons(IEnumerable<Lesson> lessons, string catalogVersion)
    {
        if (GetMeta("lesson_catalog_version") == catalogVersion)
        {
            return false;
        }

        using var connection = _db.Open();
        using var transaction = connection.BeginTransaction();
        using (var clear = connection.Command("DELETE FROM dbo.m_lesson", transaction))
        {
            clear.ExecuteNonQuery();
        }

        foreach (var lesson in lessons)
        {
            using var command = connection.Command(
                """
                INSERT INTO dbo.m_lesson (lesson_id, lang_code, topic, seq, title, code_text, points_json, notes_json, watch_point, conceptual, spec_url)
                VALUES (@id, @lang, @topic, @seq, @title, @code, @points, @notes, @watch, @concept, @url)
                """, transaction);
            command.With("@id", lesson.Id).With("@lang", lesson.LangCode).With("@topic", lesson.Topic).With("@seq", lesson.Seq).With("@title", lesson.Title)
                .With("@code", lesson.Code).With("@points", JsonSerializer.Serialize(lesson.Points, JsonOptions))
                .With("@notes", JsonSerializer.Serialize(lesson.LineNotes, JsonOptions)).With("@watch", lesson.WatchPoint)
                .With("@concept", lesson.ConceptualOutput).With("@url", lesson.SpecUrl).ExecuteNonQuery();
        }

        using (var meta = connection.Command(
            "MERGE dbo.m_meta AS t USING (SELECT 'lesson_catalog_version' AS meta_key) AS s ON t.meta_key = s.meta_key " +
            "WHEN MATCHED THEN UPDATE SET meta_value = @v WHEN NOT MATCHED THEN INSERT (meta_key, meta_value) VALUES ('lesson_catalog_version', @v);", transaction))
        {
            meta.With("@v", catalogVersion).ExecuteNonQuery();
        }

        transaction.Commit();
        return true;
    }

    public List<Lesson> GetLessons(string? langCode = null)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            "SELECT * FROM dbo.m_lesson WHERE (@lang IS NULL OR lang_code = @lang) ORDER BY lang_code, seq").With("@lang", langCode);
        using var reader = command.ExecuteReader();
        var list = new List<Lesson>();
        while (reader.Read())
        {
            list.Add(new Lesson
            {
                Id = reader.Str("lesson_id"),
                LangCode = reader.Str("lang_code"),
                Topic = reader.Str("topic"),
                Seq = reader.Int("seq"),
                Title = reader.Str("title"),
                Code = reader.Str("code_text"),
                Points = JsonSerializer.Deserialize<List<string>>(reader.Str("points_json"), JsonOptions) ?? [],
                LineNotes = JsonSerializer.Deserialize<List<LineNote>>(reader.Str("notes_json"), JsonOptions) ?? [],
                WatchPoint = reader.Str("watch_point"),
                ConceptualOutput = reader.Str("conceptual"),
                SpecUrl = reader.Str("spec_url"),
            });
        }

        return list;
    }

    // ───────────── 生成のキャッシュ ─────────────

    public string? GetCachedGeneration(string cacheKey)
    {
        using var connection = _db.Open();
        using var command = connection.Command("SELECT result_json FROM dbo.t_generation_cache WHERE cache_key = @k").With("@k", cacheKey);
        return command.ExecuteScalar() as string;
    }

    public void PutCachedGeneration(string cacheKey, string langCode, string tool, string toolVersion, long elapsedMs, string json)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            """
            MERGE dbo.t_generation_cache AS t USING (SELECT @k AS cache_key) AS s ON t.cache_key = s.cache_key
            WHEN MATCHED THEN UPDATE SET result_json = @json, created_at = @at, elapsed_ms = @ms
            WHEN NOT MATCHED THEN INSERT (cache_key, lang_code, tool_name, tool_version, created_at, elapsed_ms, result_json)
                 VALUES (@k, @lang, @tool, @ver, @at, @ms, @json);
            """)
            .With("@k", cacheKey).With("@lang", langCode).With("@tool", DefinitionRepository.Truncate(tool, 100))
            .With("@ver", DefinitionRepository.Truncate(toolVersion, 100)).With("@at", DateTime.Now).With("@ms", elapsedMs).With("@json", json);
        command.ExecuteNonQuery();
    }

    public int ClearGenerationCache()
    {
        using var connection = _db.Open();
        using var command = connection.Command("DELETE FROM dbo.t_generation_cache");
        return command.ExecuteNonQuery();
    }
}
