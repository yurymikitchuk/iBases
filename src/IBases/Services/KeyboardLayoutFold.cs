namespace IBases.Services;

/// <summary>
/// RU/EN keyboard layout-agnostic text match (QWERTY ↔ ЙЦУКЕН).
/// </summary>
public static class KeyboardLayoutFold
{
    // Separate maps: a single bidirectional dict collides on chars that exist in both
    // layouts with different meanings (e.g. ',' is EN→'б' and also RU←'?').
    private static readonly Dictionary<char, char> EnToRu;
    private static readonly Dictionary<char, char> RuToEn;

    static KeyboardLayoutFold()
    {
        const string en = "`qwertyuiop[]asdfghjkl;'zxcvbnm,./~QWERTYUIOP{}ASDFGHJKL:\"ZXCVBNM<>?";
        const string ru = "ёйцукенгшщзхъфывапролджэячсмитьбю.ЁЙЦУКЕНГШЩЗХЪФЫВАПРОЛДЖЭЯЧСМИТЬБЮ,";

        EnToRu = new Dictionary<char, char>(en.Length);
        RuToEn = new Dictionary<char, char>(ru.Length);
        for (var i = 0; i < en.Length; i++)
        {
            EnToRu[en[i]] = ru[i];
            RuToEn[ru[i]] = en[i];
        }
    }

    public static string SwapLayout(string text)
    {
        if (string.IsNullOrEmpty(text))
            return text;

        // Prefer EN→RU so ",e[ufknthbz" → "бухгалтерия"; fall back to RU→EN per char.
        var chars = text.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (EnToRu.TryGetValue(chars[i], out var toRu))
                chars[i] = toRu;
            else if (RuToEn.TryGetValue(chars[i], out var toEn))
                chars[i] = toEn;
        }

        return new string(chars);
    }

    public static bool Matches(string? text, string? query)
    {
        if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(query))
            return false;

        if (Contains(text, query))
            return true;

        var asRu = Map(query, EnToRu);
        if (!string.Equals(asRu, query, StringComparison.Ordinal) && Contains(text, asRu))
            return true;

        var asEn = Map(query, RuToEn);
        return !string.Equals(asEn, query, StringComparison.Ordinal) && Contains(text, asEn);
    }

    private static bool Contains(string text, string query)
        => text.Contains(query, StringComparison.CurrentCultureIgnoreCase);

    private static string Map(string text, Dictionary<char, char> map)
    {
        var chars = text.ToCharArray();
        var changed = false;
        for (var i = 0; i < chars.Length; i++)
        {
            if (!map.TryGetValue(chars[i], out var mapped))
                continue;
            chars[i] = mapped;
            changed = true;
        }

        return changed ? new string(chars) : text;
    }
}
