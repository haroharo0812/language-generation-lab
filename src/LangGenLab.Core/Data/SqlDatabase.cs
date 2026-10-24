using System.Reflection;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace LangGenLab.Core.Data;

/// <summary>接続先の設定（appsettings.json）。</summary>
public sealed record AppConfig(string ConnectionString)
{
    public const string DefaultConnectionString =
        @"Server=.\SQLEXPRESS;Database=LangGenLabDb;Integrated Security=true;TrustServerCertificate=true;Encrypt=false;Connect Timeout=15";

    /// <summary>実行ファイルの隣の appsettings.json を読む。無い・壊れているときは既定値（.\SQLEXPRESS の LangGenLabDb）。</summary>
    public static AppConfig Load(string? directory = null)
    {
        var path = Path.Combine(directory ?? AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(path))
        {
            return new AppConfig(DefaultConnectionString);
        }

        using var json = JsonDocument.Parse(File.ReadAllText(path));
        if (json.RootElement.TryGetProperty("ConnectionStrings", out var cs)
            && cs.TryGetProperty("LangGenLab", out var value)
            && value.GetString() is { Length: > 0 } text)
        {
            return new AppConfig(text);
        }

        return new AppConfig(DefaultConnectionString);
    }
}

/// <summary>SQL Server への接続と、DB・表の作成。</summary>
public sealed class SqlDatabase
{
    public SqlDatabase(string connectionString)
    {
        ConnectionString = connectionString;
    }

    public string ConnectionString { get; }

    public string DatabaseName => new SqlConnectionStringBuilder(ConnectionString).InitialCatalog;

    public string ServerName => new SqlConnectionStringBuilder(ConnectionString).DataSource;

    public SqlConnection Open()
    {
        var connection = new SqlConnection(ConnectionString);
        connection.Open();
        return connection;
    }

    /// <summary>DB が無ければ作り、表が無ければ作る。何度呼んでもよい。</summary>
    public void EnsureCreated()
    {
        var builder = new SqlConnectionStringBuilder(ConnectionString);
        var database = builder.InitialCatalog;
        builder.InitialCatalog = "master";
        using (var master = new SqlConnection(builder.ConnectionString))
        {
            master.Open();
            using var exists = master.CreateCommand();
            exists.CommandText = "SELECT DB_ID(@name)";
            exists.Parameters.AddWithValue("@name", database);
            if (exists.ExecuteScalar() is DBNull or null)
            {
                using var create = master.CreateCommand();

                // DB 名は識別子なのでパラメーターにできない。QUOTENAME 相当の角括弧で囲む
                create.CommandText = "CREATE DATABASE [" + database.Replace("]", "]]", StringComparison.Ordinal) + "]";
                create.ExecuteNonQuery();
            }
        }

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = ReadSchema();
        command.ExecuteNonQuery();

        // SQL Server Express は新しい DB を AUTO_CLOSE ON で作る。使っていない間に DB が閉じ、
        // 次の起動で開き直すのに数秒かかる（低スペックの PC では 5 秒以上）ので、OFF にする
        using var autoClose = connection.CreateCommand();
        autoClose.CommandText = "IF EXISTS (SELECT 1 FROM sys.databases WHERE database_id = DB_ID() AND is_auto_close_on = 1) ALTER DATABASE CURRENT SET AUTO_CLOSE OFF";
        try
        {
            autoClose.ExecuteNonQuery();
        }
        catch (SqlException)
        {
            // 権限が無ければ設定は変えない（動作には影響しない）
        }
    }

    /// <summary>テスト用: DB ごと消す。</summary>
    public void DropDatabase()
    {
        var builder = new SqlConnectionStringBuilder(ConnectionString);
        var database = builder.InitialCatalog;
        builder.InitialCatalog = "master";
        SqlConnection.ClearAllPools();
        using var master = new SqlConnection(builder.ConnectionString);
        master.Open();
        using var command = master.CreateCommand();
        var quoted = "[" + database.Replace("]", "]]", StringComparison.Ordinal) + "]";
        command.CommandText = $"IF DB_ID(@name) IS NOT NULL BEGIN ALTER DATABASE {quoted} SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE {quoted}; END";
        command.Parameters.AddWithValue("@name", database);
        command.ExecuteNonQuery();
    }

    private static string ReadSchema()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LangGenLab.Schema.sql")
            ?? throw new InvalidOperationException("埋め込みの Schema.sql が見つかりません。");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

internal static class SqlExtensions
{
    public static SqlCommand Command(this SqlConnection connection, string sql, SqlTransaction? transaction = null)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = transaction;
        return command;
    }

    public static SqlCommand With(this SqlCommand command, string name, object? value)
    {
        command.Parameters.AddWithValue(name, value ?? DBNull.Value);
        return command;
    }

    public static string Str(this SqlDataReader reader, string column) =>
        reader[column] is DBNull ? "" : Convert.ToString(reader[column], System.Globalization.CultureInfo.InvariantCulture) ?? "";

    public static DateTime? Date(this SqlDataReader reader, string column) =>
        reader[column] is DBNull ? null : Convert.ToDateTime(reader[column], System.Globalization.CultureInfo.InvariantCulture);

    public static int Int(this SqlDataReader reader, string column) =>
        reader[column] is DBNull ? 0 : Convert.ToInt32(reader[column], System.Globalization.CultureInfo.InvariantCulture);

    public static long Long(this SqlDataReader reader, string column) =>
        reader[column] is DBNull ? 0 : Convert.ToInt64(reader[column], System.Globalization.CultureInfo.InvariantCulture);

    public static bool Bool(this SqlDataReader reader, string column) =>
        reader[column] is not DBNull && Convert.ToBoolean(reader[column], System.Globalization.CultureInfo.InvariantCulture);
}
