using System.Collections.ObjectModel;
using System.IO;
using IBases.Models;
using IBases.V8i;

namespace IBases.Services;

/// <summary>Builds the launcher tree from local ibases.v8i and optional CommonInfoBases.</summary>
public static class BaseListService
{
    public const int DefaultCommonTimeoutMs = 3000;

    public static ObservableCollection<BaseNode> LoadLocalTree(string? v8iPath = null, UiPrefs? prefs = null)
        => BuildTree(LoadLocalDocument(v8iPath), prefs);

    public static V8iDocument LoadLocalDocument(string? v8iPath = null)
    {
        var path = v8iPath ?? V8iDocument.DefaultLocalPath;
        if (!File.Exists(path))
            return new V8iDocument();

        return V8iParser.ParseFile(path);
    }

    /// <summary>
    /// Local document plus sections from CommonInfoBases paths.
    /// Common sections are cloned with External=1; IDs / group paths already in local are skipped.
    /// Each common file is read with a timeout so a hung network share cannot block forever.
    /// </summary>
    public static V8iDocument LoadMergedDocument(
        string? localPath,
        IEnumerable<string>? commonPaths,
        int timeoutMsPerFile = DefaultCommonTimeoutMs)
    {
        var merged = CloneDocument(LoadLocalDocument(localPath));
        AppendCommonInfoBases(merged, commonPaths, timeoutMsPerFile, localPath);
        return merged;
    }

    /// <summary>
    /// Stock caches CommonInfoBases into local <c>ibases.v8i</c> as <c>External=1</c>.
    /// Removes those cached sections (mutates <paramref name="target"/>).
    /// </summary>
    public static int RemoveExternalSections(V8iDocument target)
        => target.Sections.RemoveAll(static s => s.IsExternal);

    /// <summary>
    /// Stock sync: drop cached <c>External=1</c>, then append from current CommonInfoBases paths.
    /// Returns how many sections were added from common files (caller persists when needed).
    /// </summary>
    public static int ReplaceExternalFromCommonInfoBases(
        V8iDocument target,
        IEnumerable<string>? commonPaths,
        int timeoutMsPerFile = DefaultCommonTimeoutMs,
        string? localPathToSkip = null)
    {
        RemoveExternalSections(target);
        return AppendCommonInfoBases(target, commonPaths, timeoutMsPerFile, localPathToSkip);
    }

    /// <summary>
    /// Appends External=1 clones from common .v8i files into <paramref name="target"/> (mutates it).
    /// Returns how many sections were added.
    /// </summary>
    public static int AppendCommonInfoBases(
        V8iDocument target,
        IEnumerable<string>? commonPaths,
        int timeoutMsPerFile = DefaultCommonTimeoutMs,
        string? localPathToSkip = null)
    {
        if (commonPaths is null)
            return 0;

        var skipLocal = NormalizeFullPath(localPathToSkip ?? V8iDocument.DefaultLocalPath);
        var knownIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var knownGroupPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        CollectKnown(target, knownIds, knownGroupPaths);

        var added = 0;
        var seenFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrEmpty(skipLocal))
            seenFiles.Add(skipLocal);

        foreach (var raw in commonPaths)
        {
            var path = (raw ?? "").Trim();
            if (path.Length == 0)
                continue;

            var full = NormalizeFullPath(path);
            if (!string.IsNullOrEmpty(full) && !seenFiles.Add(full))
                continue;

            if (!TryParseFileWithTimeout(path, timeoutMsPerFile, out var common) || common is null)
                continue;

            foreach (var section in common.Sections)
            {
                if (!string.IsNullOrEmpty(section.Id) && knownIds.Contains(section.Id))
                    continue;

                if (section.IsGroup)
                {
                    var groupPath = NormalizePath(section.GroupPath);
                    if (knownGroupPaths.Contains(groupPath))
                        continue;
                }

                var clone = CloneSection(section);
                clone.Set("External", "1");
                target.Sections.Add(clone);
                added++;

                if (!string.IsNullOrEmpty(clone.Id))
                    knownIds.Add(clone.Id);
                if (clone.IsGroup)
                    knownGroupPaths.Add(NormalizePath(clone.GroupPath));
            }
        }

        return added;
    }

    /// <summary>
    /// Writes a single-section .v8i "link" for the info-base with the given ID.
    /// Preserves opaque keys; Folder is reset to root; External=0 for a portable share file.
    /// </summary>
    public static bool TryWriteLinkFile(V8iDocument sourceList, string id, string targetPath)
    {
        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(targetPath))
            return false;

        var section = IbasesStore.FindById(sourceList, id);
        if (section is null || section.IsGroup || !section.HasConnect)
            return false;

        var clone = CloneSection(section);
        clone.Set("Folder", "/");
        clone.Set("External", "0");
        if (string.IsNullOrEmpty(clone.Id))
            clone.Set("ID", Guid.NewGuid().ToString("D"));

        var export = new V8iDocument();
        export.Sections.Add(clone);
        V8iWriter.WriteFile(targetPath, export);
        return true;
    }

    public static V8iDocument CloneDocument(V8iDocument source)
    {
        var doc = new V8iDocument();
        foreach (var section in source.Sections)
            doc.Sections.Add(CloneSection(section));
        return doc;
    }

    public static V8iSection CloneSection(V8iSection source)
    {
        var clone = new V8iSection { Name = source.Name };
        foreach (var entry in source.Entries)
            clone.Entries.Add(entry);
        return clone;
    }

    public static bool TryParseFileWithTimeout(string path, int timeoutMs, out V8iDocument? document)
    {
        document = null;
        if (string.IsNullOrWhiteSpace(path))
            return false;

        try
        {
            if (timeoutMs <= 0)
            {
                if (!File.Exists(path))
                    return false;
                document = V8iParser.ParseFile(path);
                return true;
            }

            var task = Task.Run(() =>
            {
                if (!File.Exists(path))
                    return null;
                return V8iParser.ParseFile(path);
            });

            if (!task.Wait(timeoutMs))
                return false;

            document = task.Result;
            return document is not null;
        }
        catch
        {
            return false;
        }
    }

    public static ObservableCollection<BaseNode> BuildTree(V8iDocument document, UiPrefs? prefs = null)
    {
        prefs ??= new UiPrefs();
        var sortMode = prefs.SortMode;
        var favoriteIds = new HashSet<string>(prefs.FavoriteIds ?? [], StringComparer.OrdinalIgnoreCase);
        var comments = prefs.Comments ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var icons = prefs.BaseIcons ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        var groups = document.Sections.Where(s => s.IsGroup).ToList();
        var bases = document.Sections.Where(s => !s.IsGroup).ToList();

        var groupNodes = new Dictionary<string, BaseNode>(StringComparer.OrdinalIgnoreCase);
        var orderByNodeId = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var g in groups)
        {
            var path = NormalizePath(g.GroupPath);
            var id = string.IsNullOrEmpty(g.Id) ? path : g.Id;
            comments.TryGetValue(id, out var groupComment);
            var node = new BaseNode
            {
                Id = id,
                Title = g.DisplayName,
                Kind = BaseNodeKind.Group,
                IsExternal = g.IsExternal,
                IsExpanded = false,
                Folder = NormalizePath(g.Folder),
                GroupPath = path,
                Comment = groupComment ?? "",
                OrderInTree = g.OrderInTree,
                OrderInList = g.OrderInList
            };
            groupNodes[path] = node;
            orderByNodeId[id] = g.OrderInTree;
        }

        var roots = new List<BaseNode>();

        foreach (var g in groups)
        {
            var path = NormalizePath(g.GroupPath);
            var node = groupNodes[path];
            var parentPath = NormalizePath(g.Folder);
            if (IsRootFolder(parentPath) || !groupNodes.TryGetValue(parentPath, out var parent))
                roots.Add(node);
            else
                parent.Children.Add(node);
        }

        foreach (var b in bases)
        {
            var id = string.IsNullOrEmpty(b.Id) ? Guid.NewGuid().ToString("D") : b.Id;
            comments.TryGetValue(id, out var comment);
            icons.TryGetValue(id, out var iconKey);
            var node = new BaseNode
            {
                Id = id,
                Title = b.DisplayName,
                ListName = b.Name,
                ConnectString = NormalizeConnect(b.Connect),
                Comment = comment ?? "",
                Kind = BaseNodeKind.InfoBase,
                IsExternal = b.IsExternal,
                IsFavorite = favoriteIds.Contains(id),
                IconKey = string.IsNullOrWhiteSpace(iconKey) || !IbIconCatalog.IsKnownKey(iconKey)
                    ? null
                    : IbIconCatalog.CanonicalKey(iconKey),
                AppMode = b.AppMode,
                DefaultAppMode = b.DefaultAppMode,
                Version = b.Version,
                AppArchField = b.AppArchField,
                Folder = NormalizePath(b.Folder),
                ConnectionSpeed = b.ConnectionSpeed,
                AdditionalParameters = b.AdditionalParameters,
                DisableLocalSpeechToText = b.DisableLocalSpeechToText == true,
                UseWindowsAuth = b.UseWindowsAuth,
                UseWebServerOsAuth = b.UseWebServerOsAuth,
                OrderInTree = b.OrderInTree,
                OrderInList = b.OrderInList
            };
            orderByNodeId[id] = b.OrderInTree;

            var parentPath = NormalizePath(b.Folder);
            if (IsRootFolder(parentPath) || !groupNodes.TryGetValue(parentPath, out var parent))
                roots.Add(node);
            else
                parent.Children.Add(node);
        }

        SortNodes(roots, orderByNodeId, sortMode);
        return new ObservableCollection<BaseNode>(roots);
    }

    private static void CollectKnown(
        V8iDocument document,
        HashSet<string> knownIds,
        HashSet<string> knownGroupPaths)
    {
        foreach (var section in document.Sections)
        {
            if (!string.IsNullOrEmpty(section.Id))
                knownIds.Add(section.Id);
            if (section.IsGroup)
                knownGroupPaths.Add(NormalizePath(section.GroupPath));
        }
    }

    private static string NormalizeFullPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return "";
        try
        {
            return Path.GetFullPath(path.Trim());
        }
        catch
        {
            return path.Trim();
        }
    }

    private static void SortNodes(
        IList<BaseNode> nodes,
        Dictionary<string, int> orderByNodeId,
        ListSortMode sortMode)
    {
        IOrderedEnumerable<BaseNode> query = nodes.OrderByDescending(n => n.IsFavorite);
        query = sortMode == ListSortMode.ByName
            ? query.ThenBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase)
            : query.ThenBy(n => orderByNodeId.GetValueOrDefault(n.Id, int.MaxValue))
                .ThenBy(n => n.Title, StringComparer.CurrentCultureIgnoreCase);

        var sorted = query.ToList();

        nodes.Clear();
        foreach (var n in sorted)
            nodes.Add(n);

        foreach (var g in nodes.Where(n => n.IsGroup))
            SortNodes(g.Children, orderByNodeId, sortMode);
    }

    private static bool IsRootFolder(string path) => path is "/" or "";

    private static string NormalizePath(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return "/";
        var p = folder.Replace('\\', '/').Trim();
        if (!p.StartsWith('/')) p = "/" + p;
        if (p.Length > 1) p = p.TrimEnd('/');
        return p;
    }

    private static string NormalizeConnect(string connect)
    {
        var c = connect.Trim();
        return c.EndsWith(';') ? c[..^1] : c;
    }
}
