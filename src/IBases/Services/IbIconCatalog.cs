namespace IBases.Services;

/// <summary>Built-in list-row icons for info bases (prefs key → pack URI). F1.</summary>
public static class IbIconCatalog
{
    public const string DefaultPackUri = "pack://application:,,,/Assets/Database.png";

    /// <summary>Former pack key renamed to <c>Подсистема</c> — still resolve prefs.</summary>
    public const string LegacySubsystemKey = "ИнтегрируемыеПодсистемы";

    public sealed record Entry(string Key, string Title, string PackUri);

    /// <summary>
    /// Selectable pack (excludes empty default — UI adds «По умолчанию» separately).
    /// Order is semantic (accounting → ops → org → admin → tech), not alphabetical.
    /// </summary>
    public static IReadOnlyList<Entry> Pack { get; } =
    [
        new("Бухгалтерия", "Бухгалтерия", PackOf("Бухгалтерия")),
        new("Финансы", "Финансы", PackOf("Финансы")),
        new("БанкКасса", "Банк / касса", PackOf("БанкКасса")),
        new("ПокупкиПродажи", "Покупки / продажи", PackOf("ПокупкиПродажи")),
        new("Маркетинг", "Маркетинг", PackOf("Маркетинг")),
        new("Склад", "Склад", PackOf("Склад")),
        new("Производство", "Производство", PackOf("Производство")),
        new("ТранспортДоставка", "Транспорт / доставка", PackOf("ТранспортДоставка")),
        new("Предприятие", "Предприятие", PackOf("Предприятие")),
        new("ОтчетыМониторинг", "Отчёты / мониторинг", PackOf("ОтчетыМониторинг")),
        new("ЗадачиВзаимодействия", "Задачи / взаимодействия", PackOf("ЗадачиВзаимодействия")),
        new("Органайзер", "Органайзер", PackOf("Органайзер")),
        new("Анкетирование", "Анкетирование", PackOf("Анкетирование")),
        new("БизнесПроцессы", "Бизнес-процессы", PackOf("БизнесПроцессы")),
        new("Администрирование", "Администрирование", PackOf("Администрирование")),
        new("УправлениеДоступом", "Управление доступом", PackOf("УправлениеДоступом")),
        new("Подсистема", "Подсистема", PackOf("Подсистема")),
        new("ИнструментыРазработчика", "Инструменты разработчика", PackOf("ИнструментыРазработчика")),
    ];

    public static string PackOf(string fileNameWithoutExt)
        => $"pack://application:,,,/Assets/IbIcons/{fileNameWithoutExt}.png";

    /// <summary>Map renamed / legacy prefs keys to current pack keys.</summary>
    public static string? CanonicalKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return null;

        var trimmed = key.Trim();
        if (trimmed.Equals(LegacySubsystemKey, StringComparison.OrdinalIgnoreCase))
            return "Подсистема";

        return trimmed;
    }

    /// <summary>Null/empty/unknown key → stock database icon.</summary>
    public static string ResolvePackUri(string? key)
    {
        var canonical = CanonicalKey(key);
        if (canonical == null)
            return DefaultPackUri;

        foreach (var entry in Pack)
        {
            if (entry.Key.Equals(canonical, StringComparison.OrdinalIgnoreCase))
                return entry.PackUri;
        }

        return DefaultPackUri;
    }

    public static bool IsKnownKey(string? key)
    {
        if (string.IsNullOrWhiteSpace(key))
            return true;

        var canonical = CanonicalKey(key)!;
        foreach (var entry in Pack)
        {
            if (entry.Key.Equals(canonical, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}
