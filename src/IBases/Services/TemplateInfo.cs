using System.IO;

namespace IBases.Services;

/// <summary>One creatable template entry from a *.mft section (Source=.cf or .dt).</summary>
public sealed class TemplateInfo
{
    public required string SourcePath { get; init; }
    public required string CatalogPath { get; init; }
    public string Vendor { get; init; } = "";
    public string Name { get; init; } = "";
    public string Version { get; init; } = "";
    public string Destination { get; init; } = "";
    public string ManifestPath { get; init; } = "";

    /// <summary>Parent node title in the picker tree (before '/').</summary>
    public string GroupTitle
    {
        get
        {
            var parts = SplitCatalog(CatalogPath);
            return parts.Length > 1 ? parts[0] : (string.IsNullOrWhiteSpace(Vendor) ? "Шаблоны" : Vendor);
        }
    }

    /// <summary>Leaf title in the picker tree.</summary>
    public string Title
    {
        get
        {
            var parts = SplitCatalog(CatalogPath);
            return parts.Length > 0 ? parts[^1] : Path.GetFileNameWithoutExtension(SourcePath);
        }
    }

    public string KindLabel
        => SourcePath.EndsWith(".dt", StringComparison.OrdinalIgnoreCase) ? "демо" : "конфигурация";

    public string ListSubtitle
    {
        get
        {
            var bits = new List<string>();
            if (!string.IsNullOrWhiteSpace(Version)) bits.Add(Version);
            bits.Add(KindLabel);
            return string.Join(" · ", bits);
        }
    }

    private static string[] SplitCatalog(string catalog)
        => (catalog ?? "")
            .Split('/', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
