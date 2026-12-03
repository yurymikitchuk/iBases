namespace IBases.Services;

/// <summary>
/// External navigation links accepted by stock launcher «Перейти по ссылке» (/url).
/// Schemes: e1c: (thin/thick), http(s): (thin only).
/// </summary>
public static class NavigationLink
{
    public static bool TryNormalize(string? raw, out string link, out string? error)
    {
        link = (raw ?? "").Trim();
        if (link.Length >= 2 && link[0] == '"' && link[^1] == '"')
            link = link[1..^1].Trim();

        if (string.IsNullOrEmpty(link))
        {
            error = "Укажите ссылку.";
            return false;
        }

        if (!IsExternal(link))
        {
            error = "Укажите внешнюю навигационную ссылку (e1c://… или http(s)://…).";
            return false;
        }

        error = null;
        return true;
    }

    public static bool IsExternal(string link)
    {
        if (string.IsNullOrWhiteSpace(link)) return false;
        return link.StartsWith("e1c:", StringComparison.OrdinalIgnoreCase)
               || link.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
               || link.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsHttp(string link)
        => link.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
           || link.StartsWith("https://", StringComparison.OrdinalIgnoreCase);

    /// <summary>Clipboard candidate for autofill (external or relative e1cib/…).</summary>
    public static bool LooksLikeNavigationLink(string? text)
    {
        var s = (text ?? "").Trim();
        if (s.Length == 0) return false;
        if (IsExternal(s)) return true;
        return s.StartsWith("e1cib/", StringComparison.OrdinalIgnoreCase)
               || s.StartsWith("e1cib", StringComparison.OrdinalIgnoreCase);
    }
}
