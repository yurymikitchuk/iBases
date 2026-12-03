using System.IO;
using System.Text;

namespace IBases.Services;

/// <summary>
/// Discovers creatable templates under ConfigurationTemplatesLocation (+ default tmplts).
/// Reads *.mft manifests (UTF-8), keeps sections with existing .cf / .dt Source.
/// </summary>
public static class TemplateService
{
    public static string DefaultTemplatesRoot { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "1C", "1cv8", "tmplts");

    public static IReadOnlyList<TemplateInfo> Discover(StartCfg? cfg = null)
    {
        cfg ??= StartCfgReader.Load();
        var roots = new List<string>();
        foreach (var path in cfg.ConfigurationTemplatesLocations)
            AddRoot(roots, path);
        AddRoot(roots, DefaultTemplatesRoot);

        var result = new List<TemplateInfo>();
        var seenSources = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var root in roots)
        {
            if (!Directory.Exists(root))
                continue;

            IEnumerable<string> manifests;
            try
            {
                manifests = Directory.EnumerateFiles(root, "*.mft", SearchOption.AllDirectories);
            }
            catch
            {
                continue;
            }

            foreach (var mft in manifests)
            {
                foreach (var item in ParseManifestFile(mft))
                {
                    if (!seenSources.Add(item.SourcePath))
                        continue;
                    result.Add(item);
                }
            }
        }

        return result
            .OrderBy(t => t.GroupTitle, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(t => t.Title, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(t => t.Version, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static IReadOnlyList<TemplateInfo> ParseManifestFile(string manifestPath)
    {
        try
        {
            var text = File.ReadAllText(manifestPath, Encoding.UTF8);
            return ParseManifestText(text, Path.GetDirectoryName(manifestPath) ?? "", manifestPath);
        }
        catch
        {
            return Array.Empty<TemplateInfo>();
        }
    }

    /// <summary>Parse mft content. Public for unit tests.</summary>
    public static IReadOnlyList<TemplateInfo> ParseManifestText(
        string text,
        string baseDirectory,
        string manifestPath = "")
    {
        var vendor = "";
        var name = "";
        var version = "";
        var sections = new List<(string Name, Dictionary<string, string> Values)>();
        string? currentSection = null;
        Dictionary<string, string>? currentValues = null;

        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith(';') || line.StartsWith('#'))
                continue;

            if (line.StartsWith('[') && line.EndsWith(']') && line.Length >= 2)
            {
                if (currentSection != null && currentValues != null)
                    sections.Add((currentSection, currentValues));
                currentSection = line[1..^1].Trim();
                currentValues = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                continue;
            }

            var eq = line.IndexOf('=');
            if (eq <= 0) continue;
            var key = line[..eq].Trim();
            var value = line[(eq + 1)..].Trim();

            if (currentSection == null)
            {
                if (key.Equals("Vendor", StringComparison.OrdinalIgnoreCase)) vendor = value;
                else if (key.Equals("Name", StringComparison.OrdinalIgnoreCase)) name = value;
                else if (key.Equals("Version", StringComparison.OrdinalIgnoreCase)) version = value;
                continue;
            }

            currentValues![key] = value;
        }

        if (currentSection != null && currentValues != null)
            sections.Add((currentSection, currentValues));

        var list = new List<TemplateInfo>();
        foreach (var (_, values) in sections)
        {
            if (!values.TryGetValue("Source", out var sourceRel) || string.IsNullOrWhiteSpace(sourceRel))
                continue;

            var sourcePath = Path.GetFullPath(Path.Combine(baseDirectory, sourceRel.Replace('/', '\\')));
            if (!File.Exists(sourcePath))
                continue;

            var ext = Path.GetExtension(sourcePath);
            if (!ext.Equals(".cf", StringComparison.OrdinalIgnoreCase)
                && !ext.Equals(".dt", StringComparison.OrdinalIgnoreCase))
                continue;

            var catalog = ResolveCatalog(values);
            if (string.IsNullOrWhiteSpace(catalog))
                catalog = string.IsNullOrWhiteSpace(name) ? Path.GetFileNameWithoutExtension(sourcePath) : name;

            values.TryGetValue("Destination", out var destination);

            list.Add(new TemplateInfo
            {
                SourcePath = sourcePath,
                CatalogPath = catalog.Replace('\\', '/').Trim(),
                Vendor = vendor,
                Name = name,
                Version = version,
                Destination = destination ?? "",
                ManifestPath = manifestPath
            });
        }

        return list;
    }

    private static string ResolveCatalog(Dictionary<string, string> values)
    {
        if (values.TryGetValue("Catalog_ru", out var ru) && !string.IsNullOrWhiteSpace(ru))
            return ru;
        if (values.TryGetValue("Catalog", out var any) && !string.IsNullOrWhiteSpace(any))
            return any;

        foreach (var (key, value) in values)
        {
            if (key.StartsWith("Catalog_", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(value))
                return value;
        }

        return "";
    }

    private static void AddRoot(List<string> roots, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            var full = Path.GetFullPath(path.Trim());
            if (roots.Any(r => r.Equals(full, StringComparison.OrdinalIgnoreCase)))
                return;
            roots.Add(full);
        }
        catch
        {
            // Ignore invalid paths from cfg.
        }
    }
}
