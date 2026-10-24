using System.Text.RegularExpressions;

namespace LangGenLab.Core.Models;

/// <summary>版を「新しい順」に並べる。日付があれば日付、無ければ版番号の数字を順に比べる。</summary>
public static partial class VersionOrder
{
    public static List<VersionInfo> Sort(IEnumerable<VersionInfo> versions) =>
        versions.OrderByDescending(v => v, Comparer<VersionInfo>.Create(Compare)).ToList();

    public static int Compare(VersionInfo a, VersionInfo b)
    {
        var byNumber = CompareNumbers(a.Version, b.Version);
        if (byNumber != 0)
        {
            return byNumber;
        }

        return Nullable.Compare(a.ReleasedOn, b.ReleasedOn);
    }

    /// <summary>「7.0.2」と「7.1-beta」、「3.14」と「3.9」を数字として比べる。プレビュー（-beta など）は同じ数字の正式版より前。</summary>
    public static int CompareNumbers(string a, string b)
    {
        var na = Numbers(a);
        var nb = Numbers(b);
        for (var i = 0; i < Math.Max(na.Count, nb.Count); i++)
        {
            var x = i < na.Count ? na[i] : 0;
            var y = i < nb.Count ? nb[i] : 0;
            if (x != y)
            {
                return x.CompareTo(y);
            }
        }

        var pa = IsPre(a);
        var pb = IsPre(b);
        return pa == pb ? string.CompareOrdinal(a, b) : pa ? -1 : 1;
    }

    /// <summary>年表に出す「大きな版」かどうか（x.y.0、または点が 1 つ以下の版）。</summary>
    public static bool IsMajor(string version)
    {
        if (IsPre(version))
        {
            return false;
        }

        var numbers = Numbers(version);
        return numbers.Count <= 2 || numbers[2] == 0;
    }

    public static List<int> Numbers(string version)
    {
        var head = version.Split('-', '（', ' ')[0];
        return NumberRegex().Matches(head).Select(m => int.TryParse(m.Value, out var n) ? n : 0).ToList();
    }

    private static bool IsPre(string version) =>
        version.Contains("preview", StringComparison.OrdinalIgnoreCase) || version.Contains("beta", StringComparison.OrdinalIgnoreCase)
        || version.Contains("-rc", StringComparison.OrdinalIgnoreCase) || version.Contains("alpha", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"\d+")]
    private static partial Regex NumberRegex();
}
