using LangGenLab.Core.Models;

namespace LangGenLab.Core.Sources;

/// <summary>
/// DB にいま入っている定義（その取得元のもの）と、新しく読んだ定義を比べて差分を出す。
/// 差分は「見つけた」だけで、反映は人が選んで行う（UpdateService.Apply）。
/// </summary>
public static class DiffEngine
{
    /// <summary>新しく読めた件数がこの割合を下回ったら、削除の差分は反映させない。</summary>
    public const double ShrinkGuardRatio = 0.5;

    public static List<DiffEntry> Compute(
        string sourceCode,
        string langCode,
        IReadOnlyList<SpecRecord> current,
        IReadOnlyList<SpecRecord> parsed,
        int minimumExpected)
    {
        var currentById = current.GroupBy(r => r.Kind + "|" + r.Identity).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var parsedById = parsed.GroupBy(r => r.Kind + "|" + r.Identity).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);

        var blockReason = "";
        if (parsed.Count < minimumExpected)
        {
            blockReason = $"読めた件数が {parsed.Count} 件で、想定の最低 {minimumExpected} 件を下回りました。公式ページの形が変わった可能性があるため、削除は反映しません。";
        }
        else if (current.Count > 0 && parsed.Count < current.Count * ShrinkGuardRatio)
        {
            blockReason = $"読めた件数が {parsed.Count} 件で、いまの定義（{current.Count} 件）の半分を下回りました。読み取り誤りの可能性があるため、削除は反映しません。";
        }

        var added = new List<SpecRecord>();
        var removed = new List<SpecRecord>();
        var diffs = new List<DiffEntry>();

        foreach (var (id, record) in parsedById)
        {
            if (!currentById.TryGetValue(id, out var old))
            {
                added.Add(record);
                continue;
            }

            var changed = record.Kind switch
            {
                RecordKind.Version => record.CompareText != old.CompareText,
                _ => !string.Equals(record.Value, old.Value, StringComparison.Ordinal),
            };
            if (changed)
            {
                diffs.Add(new DiffEntry
                {
                    SourceCode = sourceCode,
                    LangCode = langCode,
                    Kind = record.Kind,
                    ChangeType = ChangeType.Changed,
                    Category = record.Category,
                    OldCategory = old.Category,
                    Key = record.Key,
                    OldValue = Describe(old),
                    NewValue = Describe(record),
                    NewRecord = record,
                });
            }
        }

        foreach (var (id, record) in currentById)
        {
            if (!parsedById.ContainsKey(id))
            {
                removed.Add(record);
            }
        }

        // 同じ語が別の区分へ移ったもの（例: 文脈キーワードが予約語になった）は、削除＋追加ではなく「区分変更」にまとめる
        foreach (var add in added.Where(a => a.Kind == RecordKind.Item).ToList())
        {
            var gone = removed.FirstOrDefault(r => r.Kind == RecordKind.Item && r.Key == add.Key);
            if (gone is null)
            {
                continue;
            }

            removed.Remove(gone);
            added.Remove(add);
            diffs.Add(new DiffEntry
            {
                SourceCode = sourceCode,
                LangCode = langCode,
                Kind = RecordKind.Item,
                ChangeType = ChangeType.Moved,
                Category = add.Category,
                OldCategory = gone.Category,
                Key = add.Key,
                OldValue = gone.Category,
                NewValue = add.Category,
                NewRecord = add,
                BlockedReason = blockReason,
            });
        }

        diffs.AddRange(added.Select(a => new DiffEntry
        {
            SourceCode = sourceCode,
            LangCode = langCode,
            Kind = a.Kind,
            ChangeType = ChangeType.Added,
            Category = a.Category,
            Key = a.Key,
            NewValue = Describe(a),
            NewRecord = a,
        }));

        diffs.AddRange(removed.Select(r => new DiffEntry
        {
            SourceCode = sourceCode,
            LangCode = langCode,
            Kind = r.Kind,
            ChangeType = ChangeType.Removed,
            Category = r.Category,
            OldCategory = r.Category,
            Key = r.Key,
            OldValue = Describe(r),
            BlockedReason = blockReason,
        }));

        return diffs
            .OrderBy(d => d.Kind)
            .ThenBy(d => d.ChangeType, StringComparer.Ordinal)
            .ThenBy(d => d.Category, StringComparer.Ordinal)
            .ThenBy(d => d.Key, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>差分の一覧に出す「中身」の短い説明。</summary>
    public static string Describe(SpecRecord record) => record.Kind switch
    {
        RecordKind.Version => string.Join("・", new[] { record.Value, record.Channel, record.Detail }.Where(s => !string.IsNullOrEmpty(s))),
        RecordKind.Feature => record.Value,
        _ => record.Value,
    };
}
