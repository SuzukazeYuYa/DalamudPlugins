using System.Text;

namespace DeepDungeon.Fsd.Core;

/// <summary>
/// 使用者自行維護的黑名單名稱：自動選怪時不得主動招惹這些名稱的怪物。
/// 已被這類怪物仇恨的情況屬於必須還手，由呼叫端決定是否套用例外。
/// </summary>
public static class TargetBlacklistPolicy
{
    public static bool IsBlacklisted(string? targetName, IReadOnlyList<string>? blacklist)
    {
        if (blacklist is not { Count: > 0 } || string.IsNullOrWhiteSpace(targetName))
            return false;

        var name = targetName.Trim();
        if (name.Length == 0)
            return false;

        for (int i = 0; i < blacklist.Count; i++)
        {
            var entry = blacklist[i]?.Trim();
            if (string.IsNullOrEmpty(entry))
                continue;
            if (string.Equals(entry, name, StringComparison.OrdinalIgnoreCase))
                return true;
            // 全形空白與伺服器後綴能躲過單純的 Trim。
            if (string.Equals(Normalize(entry), Normalize(name), StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    /// <summary>存入前整理項目；沒有剩餘字元時回傳空字串。</summary>
    public static string NormalizeEntry(string? entry) => entry == null ? string.Empty : entry.Trim();

    public static bool IsDuplicate(string? entry, IReadOnlyList<string>? existing)
    {
        var candidate = NormalizeEntry(entry);
        if (candidate.Length == 0)
            return true;
        if (existing is not { Count: > 0 })
            return false;
        for (int i = 0; i < existing.Count; i++)
        {
            var current = NormalizeEntry(existing[i]);
            if (current.Length != 0 &&
                string.Equals(current, candidate, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static string Normalize(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            if (char.IsWhiteSpace(character) || character == '\u3000')
                continue;
            builder.Append(character);
        }
        return builder.ToString();
    }
}
