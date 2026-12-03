using System.IO;
using System.Text.Json;

namespace IBases.Services;

public enum ListSortMode
{
    /// <summary>Respect OrderInTree / OrderInList from v8i (stock: sort-by-name off).</summary>
    Manual = 0,

    /// <summary>Alphabetical by title (stock: «Сортировать по наименованию»).</summary>
    ByName = 1
}

/// <summary>User UI preferences — %APPDATA%\iBases\ui.json</summary>
public sealed class UiPrefs
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public double? WindowWidth { get; set; }
    public double? WindowHeight { get; set; }

    /// <summary>Favorite info-base IDs from v8i.</summary>
    public List<string>? FavoriteIds { get; set; }

    /// <summary>ID of the last successfully launched info base.</summary>
    public string? LastLaunchedId { get; set; }

    /// <summary>iBases-only comments keyed by v8i section ID (bases and groups).</summary>
    public Dictionary<string, string>? Comments { get; set; }

    /// <summary>
    /// Cached full paths to client binaries.
    /// Key: "{versionFolder}|thick" or "{versionFolder}|thin" (e.g. "8.3.26.1581|thin").
    /// </summary>
    public Dictionary<string, string>? ClientBinCache { get; set; }

    public bool DisplayAsTree { get; set; } = true;

    public bool ShowConfigurator { get; set; } = true;

    /// <summary>When false, hide the «О программе» link in the side column.</summary>
    public bool ShowAbout { get; set; } = true;

    /// <summary>When false, hide the status bar under the bases list.</summary>
    public bool ShowStatusBar { get; set; } = true;

    /// <summary>
    /// When false, hide Add / Edit / Delete (and block list mutations).
    /// Stock-like kiosk / locked list for end users.
    /// </summary>
    public bool AllowEditInfoBaseList { get; set; } = true;

    public ListSortMode SortMode { get; set; } = ListSortMode.ByName;

    public static string FilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "iBases",
        "ui.json");

    private static string LegacyFilePath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "IBStart",
        "ui.json");

    public static UiPrefs Load()
    {
        try
        {
            MigrateLegacyPrefsIfNeeded();

            if (!File.Exists(FilePath))
                return new UiPrefs();

            var json = File.ReadAllText(FilePath);
            return JsonSerializer.Deserialize<UiPrefs>(json, JsonOptions) ?? new UiPrefs();
        }
        catch
        {
            return new UiPrefs();
        }
    }

    public void Save()
    {
        try
        {
            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch
        {
            // Prefs are best-effort; ignore IO failures.
        }
    }

    /// <summary>One-shot copy from former %APPDATA%\IBStart\ui.json after rebrand.</summary>
    private static void MigrateLegacyPrefsIfNeeded()
    {
        try
        {
            if (File.Exists(FilePath) || !File.Exists(LegacyFilePath))
                return;

            var dir = Path.GetDirectoryName(FilePath);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);

            File.Copy(LegacyFilePath, FilePath);
        }
        catch
        {
            // Best-effort.
        }
    }
}
