using System.Reflection;
using System.Text.Json;
using LangGenLab.Core.Models;

namespace LangGenLab.Core.Seed;

/// <summary>
/// 同梱の初期定義。開発時に公式ページから本当に取得して反映した DB の中身を書き出したもの（--export-seed）。
/// 初めて起動した PC でも、ネットにつながずに学習を始められるようにするため。
/// </summary>
public sealed class SeedFile
{
    public DateTime FetchedAt { get; set; }
    public string Note { get; set; } = "";
    public List<SeedRecord> Records { get; set; } = [];

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = false };

    public static SeedFile? LoadEmbedded()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("LangGenLab.seed.json");
        if (stream is null)
        {
            return null;
        }

        return JsonSerializer.Deserialize<SeedFile>(stream, Options);
    }

    public string ToJson() => JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
}

public sealed class SeedRecord
{
    public string Source { get; set; } = "";
    public string Kind { get; set; } = "";
    public string Lang { get; set; } = "";
    public string Category { get; set; } = "";
    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
    public string Channel { get; set; } = "";
    public string Detail { get; set; } = "";
    public string Url { get; set; } = "";

    public SpecRecord ToRecord() => new()
    {
        Kind = Enum.Parse<RecordKind>(Kind),
        LangCode = Lang,
        Category = Category,
        Key = Key,
        Value = Value,
        Channel = Channel,
        Detail = Detail,
        DocUrl = Url,
    };

    public static SeedRecord From(SpecRecord record, string source) => new()
    {
        Source = source,
        Kind = record.Kind.ToString(),
        Lang = record.LangCode,
        Category = record.Category,
        Key = record.Key,
        Value = record.Value,
        Channel = record.Channel,
        Detail = record.Detail,
        Url = record.DocUrl,
    };
}
