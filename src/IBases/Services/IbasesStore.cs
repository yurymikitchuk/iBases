using System.IO;
using IBases.V8i;

namespace IBases.Services;

public static class IbasesStore
{
    /// <summary>Stock 1cestart wording when a section title already exists.</summary>
    public const string DuplicateNameMessage =
        "Группа или информационная база с таким наименованием существует. Введите другое наименование.";

    public static string FormatDuplicateConnectMessage(string existingName)
        => $"В списке уже есть строка \"{existingName}\" для доступа к этой информационной базе. Добавить новую?";

    public static V8iDocument Load(string? path = null)
    {
        path ??= V8iDocument.DefaultLocalPath;
        if (!File.Exists(path))
            return new V8iDocument();
        return V8iParser.ParseFile(path);
    }

    public static void Save(V8iDocument document, string? path = null)
    {
        NormalizeDocument(document);
        V8iWriter.WriteFile(path ?? V8iDocument.DefaultLocalPath, document);
    }

    public static V8iSection? FindById(V8iDocument document, string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return document.Sections.FirstOrDefault(s =>
            s.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// True if any group or info-base section already uses this title (case-insensitive).
    /// </summary>
    public static bool IsNameTaken(string name, string? excludeId = null, string? path = null)
    {
        path ??= V8iDocument.DefaultLocalPath;
        var title = SanitizeSectionName(name);
        if (string.IsNullOrEmpty(title))
            return false;
        return IsNameTaken(Load(path), title, excludeId);
    }

    /// <summary>
    /// Returns the display name of another section with the same Connect=, or null.
    /// Duplicate Connect is allowed after user confirmation (stock behaviour).
    /// </summary>
    public static string? FindNameByConnect(string connect, string? excludeId = null, string? path = null)
    {
        path ??= V8iDocument.DefaultLocalPath;
        var connectValue = V8iSection.NormalizeConnectValue(connect);
        if (string.IsNullOrEmpty(connectValue))
            return null;

        foreach (var section in Load(path).Sections)
        {
            if (!section.HasConnect)
                continue;
            if (!string.IsNullOrWhiteSpace(excludeId)
                && section.Id.Equals(excludeId, StringComparison.OrdinalIgnoreCase))
                continue;
            if (ConnectEquals(section.Connect, connectValue))
                return section.Name;
        }

        return null;
    }

    public static bool TryUpdate(string id, Action<V8iSection> update, string? path = null)
    {
        path ??= V8iDocument.DefaultLocalPath;
        var doc = Load(path);
        var section = FindById(doc, id);
        if (section == null || section.IsExternal)
            return false;

        update(section);
        var title = SanitizeSectionName(section.Name);
        if (string.IsNullOrEmpty(title) || IsNameTaken(doc, title, id))
            return false;
        section.Name = title;
        if (section.HasConnect)
            section.Set("Connect", V8iSection.NormalizeConnectValue(section.Connect));

        Save(doc, path);
        return true;
    }

    /// <summary>
    /// Info-base sections (with Connect) from a .v8i link or list file.
    /// </summary>
    public static IReadOnlyList<V8iSection> ReadInfoBaseSections(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return Array.Empty<V8iSection>();

        try
        {
            return V8iParser.ParseFile(path)
                .Sections
                .Where(s => s.HasConnect)
                .ToList();
        }
        catch
        {
            return Array.Empty<V8iSection>();
        }
    }

    /// <summary>
    /// Copies non-structural keys from a link/common section into a new local entry
    /// (ID / Folder / External / Order* stay owned by <see cref="TryAddBase"/>).
    /// </summary>
    public static void CopyLinkSourceKeys(V8iSection source, V8iSection target)
    {
        foreach (var (key, value) in source.Entries)
        {
            if (IsStructuralLinkKey(key))
                continue;
            target.Set(key, value);
        }
    }

    private static bool IsStructuralLinkKey(string key)
        => key.Equals("Connect", StringComparison.OrdinalIgnoreCase)
           || key.Equals("ID", StringComparison.OrdinalIgnoreCase)
           || key.Equals("Folder", StringComparison.OrdinalIgnoreCase)
           || key.Equals("External", StringComparison.OrdinalIgnoreCase)
           || key.Equals("OrderInList", StringComparison.OrdinalIgnoreCase)
           || key.Equals("OrderInTree", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Adds a local info-base section (External=0). Returns new ID or null on failure.
    /// Rejects duplicate names; duplicate Connect is allowed (UI confirms first).
    /// </summary>
    public static string? TryAddBase(
        string name,
        string connect,
        string folder,
        Action<V8iSection>? configure = null,
        string? path = null)
    {
        path ??= V8iDocument.DefaultLocalPath;
        var title = SanitizeSectionName(name);
        var connectValue = V8iSection.NormalizeConnectValue(connect);
        if (string.IsNullOrEmpty(title) || string.IsNullOrEmpty(connectValue))
            return null;

        var doc = Load(path);
        var target = NormalizeFolder(folder);
        if (!IsValidFolderTarget(doc, target))
            return null;
        if (IsNameTaken(doc, title, excludeId: null))
            return null;

        var id = Guid.NewGuid().ToString();
        var section = new V8iSection { Name = title };
        section.Set("Connect", connectValue);
        section.Set("ID", id);
        section.Set("OrderInList", NextOrderInList(doc).ToString());
        section.Set("Folder", target);
        section.Set("OrderInTree", NextOrderInTree(doc).ToString());
        section.Set("External", "0");
        section.Set("ClientConnectionSpeed", "Normal");
        section.Set("App", "Auto");
        section.Set("WA", "1");
        section.Set("Version", "8.3");
        section.Set("DisableLocalSpeechToText", "0");
        configure?.Invoke(section);

        doc.Sections.Add(section);
        Save(doc, path);
        return id;
    }

    /// <summary>
    /// Adds a local group section (no Connect, OrderInList=-1). Returns new ID or null.
    /// </summary>
    public static string? TryAddGroup(string name, string folder, string? path = null)
    {
        path ??= V8iDocument.DefaultLocalPath;
        var title = SanitizeSectionName(name);
        if (string.IsNullOrEmpty(title))
            return null;

        var doc = Load(path);
        var target = NormalizeFolder(folder);
        if (!IsValidFolderTarget(doc, target))
            return null;
        if (IsNameTaken(doc, title, excludeId: null))
            return null;

        var id = Guid.NewGuid().ToString();
        var section = new V8iSection { Name = title };
        section.Set("ID", id);
        section.Set("OrderInList", "-1");
        section.Set("Folder", target);
        section.Set("OrderInTree", NextOrderInTree(doc).ToString());
        section.Set("External", "0");

        doc.Sections.Add(section);
        Save(doc, path);
        return id;
    }

    public static bool TryRemove(string id, string? path = null)
    {
        path ??= V8iDocument.DefaultLocalPath;
        var doc = Load(path);
        var section = FindById(doc, id);
        if (section == null || section.IsExternal)
            return false;

        // Stock: deleting a group removes nested list entries as well.
        if (section.IsGroup)
        {
            var groupPath = NormalizeFolder(section.GroupPath);
            doc.Sections.RemoveAll(s =>
                ReferenceEquals(s, section)
                || IsUnderFolder(s.Folder, groupPath));
        }
        else
        {
            doc.Sections.Remove(section);
        }

        Save(doc, path);
        return true;
    }

    /// <summary>
    /// Moves a local base or group under <paramref name="newFolder"/> (group path or "/").
    /// For groups, rewrites nested Folder= prefixes like rename.
    /// Places the item at the end of the target folder by <c>OrderInTree</c>.
    /// </summary>
    public static bool TryMoveToFolder(string id, string newFolder, string? path = null)
    {
        path ??= V8iDocument.DefaultLocalPath;
        var doc = Load(path);
        var section = FindById(doc, id);
        if (section == null || section.IsExternal)
            return false;

        var target = NormalizeFolder(newFolder);
        if (!IsValidFolderTarget(doc, target))
            return false;

        var current = NormalizeFolder(section.Folder);
        if (current.Equals(target, StringComparison.OrdinalIgnoreCase))
            return true;

        if (section.IsGroup)
        {
            var oldPath = NormalizeFolder(section.GroupPath);
            // Cannot move a group into itself or into a descendant.
            if (target.Equals(oldPath, StringComparison.OrdinalIgnoreCase)
                || IsUnderFolder(target, oldPath))
                return false;

            section.Set("Folder", target);
            var newPath = NormalizeFolder(section.GroupPath);
            if (!oldPath.Equals(newPath, StringComparison.OrdinalIgnoreCase))
                RewriteFolderPrefix(doc, oldPath, newPath);
        }
        else
        {
            section.Set("Folder", target);
        }

        AssignOrderInTreeAtEnd(doc, section, target);
        Save(doc, path);
        return true;
    }

    /// <summary>
    /// Rewrites peer order to match <paramref name="orderedIds"/>.
    /// Tree mode: peers share one Folder, writes <c>OrderInTree</c>.
    /// List mode: all info bases, writes <c>OrderInList</c> (groups unchanged).
    /// </summary>
    public static bool TryApplyOrder(IReadOnlyList<string> orderedIds, bool treeMode, string? path = null)
    {
        if (orderedIds == null || orderedIds.Count == 0)
            return false;

        path ??= V8iDocument.DefaultLocalPath;
        var doc = Load(path);

        var sections = new List<V8iSection>(orderedIds.Count);
        foreach (var id in orderedIds)
        {
            var section = FindById(doc, id);
            if (section == null)
                return false;
            sections.Add(section);
        }

        if (treeMode)
        {
            var folder = NormalizeFolder(sections[0].Folder);
            if (sections.Any(s => !NormalizeFolder(s.Folder).Equals(folder, StringComparison.OrdinalIgnoreCase)))
                return false;

            // External=1 (CommonInfoBases) is never rewritten in the local v8i. B4.
            var peerIds = doc.Sections
                .Where(s => !s.IsExternal
                            && NormalizeFolder(s.Folder).Equals(folder, StringComparison.OrdinalIgnoreCase))
                .Select(s => s.Id)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (peerIds.Count != orderedIds.Count
                || orderedIds.Any(id => !peerIds.Contains(id)))
                return false;

            for (var i = 0; i < sections.Count; i++)
                sections[i].Set("OrderInTree", ((i + 1) * 1024).ToString());
        }
        else
        {
            if (sections.Any(s => s.IsGroup || s.IsExternal))
                return false;

            var baseIds = doc.Sections
                .Where(s => !s.IsGroup && !s.IsExternal)
                .Select(s => s.Id)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            if (baseIds.Count != orderedIds.Count
                || orderedIds.Any(id => !baseIds.Contains(id)))
                return false;

            for (var i = 0; i < sections.Count; i++)
                sections[i].Set("OrderInList", ((i + 1) * 1024).ToString());
        }

        Save(doc, path);
        return true;
    }

    private static void AssignOrderInTreeAtEnd(V8iDocument document, V8iSection section, string targetFolder)
    {
        var max = 0;
        foreach (var peer in document.Sections)
        {
            if (peer.Id.Equals(section.Id, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!NormalizeFolder(peer.Folder).Equals(targetFolder, StringComparison.OrdinalIgnoreCase))
                continue;
            if (peer.OrderInTree > max)
                max = peer.OrderInTree;
        }

        section.Set("OrderInTree", (max <= 0 ? 1024 : max + 1024).ToString());
    }

    /// <summary>Root + all group paths for Folder pickers.</summary>
    public static IReadOnlyList<FolderChoice> ListFolderChoices(string? path = null)
    {
        var doc = Load(path);
        var list = new List<FolderChoice>
        {
            new("/", "Корень списка")
        };

        foreach (var g in doc.Sections.Where(s => s.IsGroup))
        {
            var groupPath = NormalizeFolder(g.GroupPath);
            list.Add(new FolderChoice(groupPath, groupPath));
        }

        return list
            .OrderBy(c => c.Path == "/" ? "" : c.Path, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public readonly record struct FolderChoice(string Path, string Display);

    private static bool IsValidFolderTarget(V8iDocument document, string target)
    {
        if (target == "/") return true;
        return document.Sections.Any(s =>
            s.IsGroup && NormalizeFolder(s.GroupPath).Equals(target, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Renames a group section and rewrites Folder= for all nested entries
    /// (stock keeps the tree by updating the path prefix).
    /// </summary>
    public static bool TryRenameGroup(string id, string newName, string? path = null)
    {
        path ??= V8iDocument.DefaultLocalPath;
        var doc = Load(path);
        var section = FindById(doc, id);
        if (section == null || !section.IsGroup || section.IsExternal)
            return false;

        return TryUpdateGroup(id, newName, section.Folder, path);
    }

    /// <summary>
    /// Renames a local group and/or moves it under <paramref name="newFolder"/> in one write.
    /// </summary>
    public static bool TryUpdateGroup(string id, string newName, string newFolder, string? path = null)
    {
        path ??= V8iDocument.DefaultLocalPath;
        var name = SanitizeGroupName(newName);
        if (string.IsNullOrEmpty(name))
            return false;

        var doc = Load(path);
        var section = FindById(doc, id);
        if (section == null || !section.IsGroup || section.IsExternal)
            return false;

        var target = NormalizeFolder(newFolder);
        if (!IsValidFolderTarget(doc, target))
            return false;

        var oldPath = NormalizeFolder(section.GroupPath);
        if (target.Equals(oldPath, StringComparison.OrdinalIgnoreCase)
            || IsUnderFolder(target, oldPath))
            return false;

        if (IsNameTaken(doc, name, id))
            return false;

        var nameSame = section.Name.Equals(name, StringComparison.Ordinal);
        var folderSame = NormalizeFolder(section.Folder).Equals(target, StringComparison.OrdinalIgnoreCase);
        if (nameSame && folderSame)
            return true;

        section.Name = name;
        section.Set("Folder", target);
        var newPath = NormalizeFolder(section.GroupPath);
        if (!oldPath.Equals(newPath, StringComparison.OrdinalIgnoreCase))
            RewriteFolderPrefix(doc, oldPath, newPath);

        Save(doc, path);
        return true;
    }

    private static bool IsNameTaken(V8iDocument document, string sanitizedName, string? excludeId)
    {
        foreach (var section in document.Sections)
        {
            if (!string.IsNullOrWhiteSpace(excludeId)
                && section.Id.Equals(excludeId, StringComparison.OrdinalIgnoreCase))
                continue;
            if (section.Name.Equals(sanitizedName, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool ConnectEquals(string a, string b)
        => string.Equals(
            V8iSection.NormalizeConnectValue(a),
            V8iSection.NormalizeConnectValue(b),
            StringComparison.OrdinalIgnoreCase);

    private static string SanitizeGroupName(string? name) => SanitizeSectionName(name);

    private static string SanitizeSectionName(string? name)
    {
        var n = (name ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        if (n.Length == 0) return "";
        // Section headers cannot contain brackets.
        return n.Replace('[', '(').Replace(']', ')');
    }

    private static int NextOrderInList(V8iDocument document)
    {
        var max = 0;
        foreach (var section in document.Sections)
        {
            if (section.IsGroup) continue;
            if (section.OrderInList > max)
                max = section.OrderInList;
        }
        return max <= 0 ? 1024 : max + 1024;
    }

    private static int NextOrderInTree(V8iDocument document)
    {
        var max = 0;
        foreach (var section in document.Sections)
        {
            if (section.OrderInTree > max)
                max = section.OrderInTree;
        }
        return max <= 0 ? 1024 : max + 1024;
    }

    private static void RewriteFolderPrefix(V8iDocument document, string oldPath, string newPath)
    {
        foreach (var section in document.Sections)
        {
            var folder = NormalizeFolder(section.Folder);
            if (folder.Equals(oldPath, StringComparison.OrdinalIgnoreCase))
            {
                section.Set("Folder", newPath);
            }
            else if (folder.StartsWith(oldPath + "/", StringComparison.OrdinalIgnoreCase))
            {
                section.Set("Folder", newPath + folder[oldPath.Length..]);
            }
        }
    }

    /// <summary>
    /// Loads local ibases.v8i once, repairs known corruptions, rewrites if needed.
    /// Use on startup / reload so the UI tree does not parse the file a second time.
    /// </summary>
    public static V8iDocument LoadRepaired(string? path = null)
        => LoadRepaired(path, out _);

    /// <summary>
    /// Same as <see cref="LoadRepaired(string?)"/>; <paramref name="rewritten"/> is true when the file was saved.
    /// </summary>
    public static V8iDocument LoadRepaired(string? path, out bool rewritten)
    {
        rewritten = false;
        path ??= V8iDocument.DefaultLocalPath;
        if (!File.Exists(path))
            return new V8iDocument();

        var bytes = File.ReadAllBytes(path);
        var encoding = V8iParser.DetectEncoding(bytes);
        var original = V8iParser.Decode(bytes, encoding);
        var doc = V8iParser.Parse(original);
        NormalizeDocument(doc);
        SplitMergedSections(doc);
        var repaired = V8iWriter.WriteToString(doc);
        if (string.Equals(NormalizeNewlines(original), NormalizeNewlines(repaired), StringComparison.Ordinal))
            return doc;

        Save(doc, path);
        rewritten = true;
        return doc;
    }

    /// <summary>
    /// Repairs known corruptions (e.g. truncated "]" headers) and rewrites the file.
    /// </summary>
    public static bool TryRepair(string? path = null)
    {
        path ??= V8iDocument.DefaultLocalPath;
        if (!File.Exists(path))
            return false;

        LoadRepaired(path, out var rewritten);
        return rewritten;
    }

    private static string NormalizeNewlines(string text)
        => text.Replace("\r\n", "\n").Replace('\r', '\n').TrimStart('\uFEFF');

    private static void NormalizeDocument(V8iDocument document)
    {
        foreach (var section in document.Sections)
        {
            if (string.IsNullOrWhiteSpace(section.Name))
                section.Name = string.IsNullOrWhiteSpace(section.Id)
                    ? "Группа"
                    : "Группа";

            // Drop duplicate keys, keep first.
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var i = 0; i < section.Entries.Count; i++)
            {
                var key = section.Entries[i].Key;
                if (string.IsNullOrEmpty(key) || key == "]" || key.StartsWith('['))
                {
                    section.Entries.RemoveAt(i--);
                    continue;
                }

                if (!seen.Add(key))
                    section.Entries.RemoveAt(i--);
            }
        }
    }

    private static void SplitMergedSections(V8iDocument document)
    {
        // If a Connect section also has a second ID + OrderInList=-1, split the trailing group fields out.
        for (var i = 0; i < document.Sections.Count; i++)
        {
            var section = document.Sections[i];
            if (!section.HasConnect) continue;

            var idIndexes = new List<int>();
            for (var e = 0; e < section.Entries.Count; e++)
            {
                if (section.Entries[e].Key.Equals("ID", StringComparison.OrdinalIgnoreCase))
                    idIndexes.Add(e);
            }

            if (idIndexes.Count < 2) continue;

            var secondIdAt = idIndexes[1];
            var tail = section.Entries.Skip(secondIdAt).ToList();
            section.Entries.RemoveRange(secondIdAt, section.Entries.Count - secondIdAt);

            var group = new V8iSection { Name = "Группа" };
            foreach (var entry in tail)
                group.Entries.Add(entry);
            document.Sections.Insert(i + 1, group);
            i++;
        }
    }

    private static string NormalizeFolder(string? folder)
    {
        if (string.IsNullOrWhiteSpace(folder)) return "/";
        var p = folder.Replace('\\', '/').Trim();
        if (!p.StartsWith('/')) p = "/" + p;
        if (p.Length > 1) p = p.TrimEnd('/');
        return p;
    }

    private static bool IsUnderFolder(string? folder, string groupPath)
    {
        var f = NormalizeFolder(folder);
        var g = NormalizeFolder(groupPath);
        return f.Equals(g, StringComparison.OrdinalIgnoreCase)
               || f.StartsWith(g + "/", StringComparison.OrdinalIgnoreCase);
    }
}
