namespace LangGenLab.Core.Data;

/// <summary>実行環境の作成・最新化の記録 1 件。</summary>
public sealed record EnvironmentHistoryEntry(
    long Id,
    DateTime StartedAt,
    DateTime? FinishedAt,
    string RuntimeKey,
    string RuntimeTitle,
    string Action,
    string OldVersion,
    string NewVersion,
    bool IsPreview,
    string Result,
    string DownloadUrl,
    string HashText,
    string InstallDir,
    string Message,
    string RunBy);

/// <summary>実行環境の作成・最新化の記録（t_environment_history）。</summary>
public sealed class EnvironmentRepository
{
    private readonly SqlDatabase _db;

    public EnvironmentRepository(SqlDatabase db)
    {
        _db = db;
    }

    /// <summary>始めたときに 1 行入れ、その番号を返す（途中で落ちても「始めた」ことは残る）。</summary>
    public long Start(string key, string title, string action, string oldVersion, string newVersion, bool preview, string downloadUrl, string hash, string runBy)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            """
            INSERT INTO dbo.t_environment_history (started_at, runtime_key, runtime_title, action, old_version, new_version, is_preview, result, download_url, hash_text, install_dir, message, run_by)
            OUTPUT INSERTED.history_id
            VALUES (@at, @key, @title, @action, @old, @new, @preview, N'実行中', @url, @hash, N'', N'', @by)
            """)
            .With("@at", DateTime.Now).With("@key", key).With("@title", DefinitionRepository.Truncate(title, 100)).With("@action", action)
            .With("@old", DefinitionRepository.Truncate(oldVersion, 100)).With("@new", DefinitionRepository.Truncate(newVersion, 100)).With("@preview", preview)
            .With("@url", DefinitionRepository.Truncate(downloadUrl, 500)).With("@hash", DefinitionRepository.Truncate(hash, 200)).With("@by", DefinitionRepository.Truncate(runBy, 100));
        return (long)command.ExecuteScalar()!;
    }

    public void Finish(long id, string result, string newVersion, string installDir, string message)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            "UPDATE dbo.t_environment_history SET finished_at = @at, result = @result, new_version = @new, install_dir = @dir, message = @msg WHERE history_id = @id")
            .With("@at", DateTime.Now).With("@result", result).With("@new", DefinitionRepository.Truncate(newVersion, 100))
            .With("@dir", DefinitionRepository.Truncate(installDir, 400)).With("@msg", message).With("@id", id);
        command.ExecuteNonQuery();
    }

    public List<EnvironmentHistoryEntry> GetHistory(int top = 300)
    {
        using var connection = _db.Open();
        using var command = connection.Command(
            """
            SELECT TOP (@top) history_id, started_at, finished_at, runtime_key, runtime_title, action, old_version, new_version, is_preview,
                   result, download_url, hash_text, install_dir, message, run_by
            FROM dbo.t_environment_history ORDER BY started_at DESC, history_id DESC
            """).With("@top", top);
        using var reader = command.ExecuteReader();
        var list = new List<EnvironmentHistoryEntry>();
        while (reader.Read())
        {
            list.Add(new EnvironmentHistoryEntry(
                reader.GetInt64(0), reader.GetDateTime(1), reader.IsDBNull(2) ? null : reader.GetDateTime(2),
                reader.Str("runtime_key"), reader.Str("runtime_title"), reader.Str("action"), reader.Str("old_version"), reader.Str("new_version"),
                reader.GetBoolean(8), reader.Str("result"), reader.Str("download_url"), reader.Str("hash_text"), reader.Str("install_dir"),
                reader.Str("message"), reader.Str("run_by")));
        }

        return list;
    }
}
