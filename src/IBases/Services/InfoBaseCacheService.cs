using System.Globalization;
using System.IO;

namespace IBases.Services;

/// <summary>
/// Local/Roaming 1C client cache folders for an info-base ID
/// (%LOCALAPPDATA%|%APPDATA%\1C\1cv8\&lt;id&gt;, plus 1Cv82 / 1Cv81).
/// </summary>
public static class InfoBaseCacheService
{
    private static readonly string[] ProfileRoots =
    [
        "1cv8",
        "1Cv82",
        "1Cv81"
    ];

    public static IReadOnlyList<string> EnumerateLocalDirs(string? infoBaseId)
        => EnumerateDirs(infoBaseId, Environment.SpecialFolder.LocalApplicationData);

    public static IReadOnlyList<string> EnumerateRoamingDirs(string? infoBaseId)
        => EnumerateDirs(infoBaseId, Environment.SpecialFolder.ApplicationData);

    public static long MeasureBytes(IEnumerable<string> directories)
    {
        long total = 0;
        foreach (var dir in directories)
            total += MeasureDirectoryBytes(dir);
        return total;
    }

    public static string FormatSize(long bytes)
    {
        if (bytes < 0)
            bytes = 0;

        var culture = CultureInfo.GetCultureInfo("ru-RU");
        const double kb = 1024d;
        const double mb = kb * 1024d;
        const double gb = mb * 1024d;

        if (bytes < kb)
            return string.Format(culture, "{0} Б", bytes);
        if (bytes < mb)
            return string.Format(culture, "{0:0.#} КБ", bytes / kb);
        if (bytes < gb)
            return string.Format(culture, "{0:0.#} МБ", bytes / mb);
        return string.Format(culture, "{0:0.##} ГБ", bytes / gb);
    }

    /// <summary>Deletes existing cache directories. Returns deleted count and first error message.</summary>
    public static (int Deleted, string? Error) Clear(
        string? infoBaseId,
        bool clearLocal,
        bool clearRoaming)
    {
        var targets = new List<string>();
        if (clearLocal)
            targets.AddRange(EnumerateLocalDirs(infoBaseId));
        if (clearRoaming)
            targets.AddRange(EnumerateRoamingDirs(infoBaseId));

        if (targets.Count == 0)
            return (0, null);

        var deleted = 0;
        string? firstError = null;
        foreach (var dir in targets)
        {
            try
            {
                Directory.Delete(dir, recursive: true);
                deleted++;
            }
            catch (Exception ex)
            {
                firstError ??= ex.Message;
            }
        }

        return (deleted, firstError);
    }

    public static string? FirstExistingDir(IReadOnlyList<string> dirs)
        => dirs.FirstOrDefault(Directory.Exists);

    private static IReadOnlyList<string> EnumerateDirs(
        string? infoBaseId,
        Environment.SpecialFolder folder)
    {
        if (string.IsNullOrWhiteSpace(infoBaseId))
            return Array.Empty<string>();

        var id = infoBaseId.Trim();
        var root = Environment.GetFolderPath(folder);
        if (string.IsNullOrEmpty(root))
            return Array.Empty<string>();

        var found = new List<string>();
        foreach (var profile in ProfileRoots)
        {
            var dir = Path.Combine(root, "1C", profile, id);
            if (Directory.Exists(dir))
                found.Add(dir);
        }

        return found;
    }

    private static long MeasureDirectoryBytes(string path)
    {
        long total = 0;
        try
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories))
            {
                try
                {
                    total += new FileInfo(file).Length;
                }
                catch
                {
                    // Skip locked / disappearing files.
                }
            }
        }
        catch
        {
            // Skip inaccessible trees.
        }

        return total;
    }
}
