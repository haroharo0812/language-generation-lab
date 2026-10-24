using System.Text.Json;

namespace LangGenLab.Core.Generation;

/// <summary>
/// ソースマップ（Source Map v3）の mappings を読む。Base64 VLQ で、
/// 「出力の何行目の何文字目が、元のソースの何行目の何文字目か」が書かれている。
/// </summary>
public static class SourceMap
{
    private const string Base64 = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/";

    public sealed record Segment(int GeneratedLine, int GeneratedColumn, int SourceIndex, int SourceLine, int SourceColumn);

    /// <summary>.js.map の JSON から全セグメントを読む（行・列は 0 始まり）。</summary>
    public static List<Segment> Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var mappings = doc.RootElement.GetProperty("mappings").GetString() ?? "";
        return Decode(mappings);
    }

    public static List<Segment> Decode(string mappings)
    {
        var segments = new List<Segment>();
        var sourceIndex = 0;
        var sourceLine = 0;
        var sourceColumn = 0;
        var line = 0;
        foreach (var group in mappings.Split(';'))
        {
            var column = 0;
            foreach (var segment in group.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var values = DecodeVlq(segment);
                column += values[0];
                if (values.Count >= 4)
                {
                    sourceIndex += values[1];
                    sourceLine += values[2];
                    sourceColumn += values[3];
                    segments.Add(new Segment(line, column, sourceIndex, sourceLine, sourceColumn));
                }
            }

            line++;
        }

        return segments;
    }

    /// <summary>出力の各行（0 始まり）が、元のソースの何行目（1 始まり）から来たか。</summary>
    public static Dictionary<int, int> LineMap(IEnumerable<Segment> segments) =>
        segments.GroupBy(s => s.GeneratedLine).ToDictionary(g => g.Key, g => g.OrderBy(s => s.GeneratedColumn).First().SourceLine + 1);

    public static List<int> DecodeVlq(string text)
    {
        var values = new List<int>();
        var shift = 0;
        var value = 0;
        foreach (var c in text)
        {
            var digit = Base64.IndexOf(c, StringComparison.Ordinal);
            if (digit < 0)
            {
                throw new FormatException("ソースマップの mappings に不正な文字があります: " + c);
            }

            var continuation = (digit & 32) != 0;
            value += (digit & 31) << shift;
            if (continuation)
            {
                shift += 5;
                continue;
            }

            var negative = (value & 1) == 1;
            value >>= 1;
            values.Add(negative ? -value : value);
            value = 0;
            shift = 0;
        }

        return values;
    }
}
