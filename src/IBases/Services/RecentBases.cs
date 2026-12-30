namespace IBases.Services;

/// <summary>MRU of successfully launched info bases (UI-prefs).</summary>
public static class RecentBases
{
    public const int DefaultCount = 4;
    public const int MaxCount = 99;

    public static int ClampCount(int count) => Math.Clamp(count, 0, MaxCount);

    public static void Normalize(UiPrefs prefs)
    {
        prefs.RememberRecentCount = ClampCount(prefs.RememberRecentCount);
        SeedFromLastLaunchedIfEmpty(prefs);
        Trim(prefs);
    }

    public static void Remember(UiPrefs prefs, string? id)
    {
        var n = ClampCount(prefs.RememberRecentCount);
        if (n <= 0 || string.IsNullOrWhiteSpace(id))
            return;

        var list = prefs.RecentIds ??= new List<string>();
        list.RemoveAll(x => x.Equals(id, StringComparison.OrdinalIgnoreCase));
        list.Insert(0, id.Trim());
        Trim(prefs);
    }

    public static void Remove(UiPrefs prefs, string? id)
    {
        if (prefs.RecentIds is null || string.IsNullOrWhiteSpace(id))
            return;
        prefs.RecentIds.RemoveAll(x => x.Equals(id, StringComparison.OrdinalIgnoreCase));
    }

    public static void Trim(UiPrefs prefs)
    {
        var n = ClampCount(prefs.RememberRecentCount);
        if (prefs.RecentIds is null)
            return;

        if (n <= 0)
        {
            prefs.RecentIds.Clear();
            return;
        }

        Dedupe(prefs.RecentIds);
        if (prefs.RecentIds.Count > n)
            prefs.RecentIds.RemoveRange(n, prefs.RecentIds.Count - n);
    }

    public static bool HasRemembered(UiPrefs prefs) =>
        ClampCount(prefs.RememberRecentCount) > 0
        && prefs.RecentIds is { Count: > 0 };

    private static void SeedFromLastLaunchedIfEmpty(UiPrefs prefs)
    {
        if (ClampCount(prefs.RememberRecentCount) <= 0)
            return;
        // Empty list after «Очистить» must stay empty; seed only when history was never stored.
        if (prefs.RecentIds is not null)
            return;
        if (string.IsNullOrWhiteSpace(prefs.LastLaunchedId))
            return;

        prefs.RecentIds = [prefs.LastLaunchedId.Trim()];
    }

    private static void Dedupe(List<string> ids)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < ids.Count;)
        {
            var id = ids[i]?.Trim() ?? "";
            if (id.Length == 0 || !seen.Add(id))
                ids.RemoveAt(i);
            else
            {
                ids[i] = id;
                i++;
            }
        }
    }
}
