using IBases.Services;
using IBases.V8i;
using Xunit;

namespace IBases.Tests;

public class CommonInfoBasesTests
{
    [Fact]
    public void AppendCommonInfoBases_marks_external_and_skips_duplicate_ids()
    {
        var localPath = TempV8i(
            "[Локальная]\r\n" +
            "Connect=File=\"D:\\Local\";\r\n" +
            "ID=11111111-1111-1111-1111-111111111111\r\n" +
            "OrderInList=0\r\nFolder=/\r\nOrderInTree=0\r\nExternal=0\r\nApp=Auto\r\n");

        var commonPath = TempV8i(
            "[Общая группа]\r\n" +
            "ID=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\r\n" +
            "OrderInList=-1\r\nFolder=/\r\nOrderInTree=10\r\nExternal=0\r\n" +
            "[Общая база]\r\n" +
            "Connect=File=\"D:\\Common\";\r\n" +
            "ID=22222222-2222-2222-2222-222222222222\r\n" +
            "OrderInList=0\r\nFolder=/Общая группа\r\nOrderInTree=20\r\nExternal=0\r\nApp=ThinClient\r\n" +
            "[Локальная]\r\n" +
            "Connect=File=\"D:\\Local\";\r\n" +
            "ID=11111111-1111-1111-1111-111111111111\r\n" +
            "OrderInList=0\r\nFolder=/\r\nOrderInTree=0\r\nExternal=0\r\nApp=Auto\r\n");

        try
        {
            var doc = BaseListService.LoadMergedDocument(localPath, [commonPath], timeoutMsPerFile: 2000);
            Assert.Equal(3, doc.Sections.Count);

            var local = Assert.Single(doc.Sections, s => s.Id.Equals("11111111-1111-1111-1111-111111111111", StringComparison.OrdinalIgnoreCase));
            Assert.False(local.IsExternal);

            var group = Assert.Single(doc.Sections, s => s.IsGroup);
            Assert.Equal("Общая группа", group.Name);
            Assert.True(group.IsExternal);

            var common = Assert.Single(doc.Sections, s => s.Id.Equals("22222222-2222-2222-2222-222222222222", StringComparison.OrdinalIgnoreCase));
            Assert.True(common.IsExternal);
            Assert.Equal("ThinClient", common.Get("App"));

            var tree = BaseListService.BuildTree(doc);
            Assert.Contains(tree, n => n.Title == "Локальная" && !n.IsExternal);
            var commonGroup = Assert.Single(tree, n => n.Title == "Общая группа");
            Assert.True(commonGroup.IsExternal);
            Assert.Contains(commonGroup.Children, c => c.Title == "Общая база" && c.IsExternal);
        }
        finally
        {
            TryDelete(localPath);
            TryDelete(commonPath);
        }
    }

    [Fact]
    public void RemoveExternalSections_purges_stale_common_cache_from_local_file()
    {
        var localPath = TempV8i(
            "[Локальная]\r\n" +
            "Connect=File=\"D:\\Local\";\r\n" +
            "ID=11111111-1111-1111-1111-111111111111\r\n" +
            "OrderInList=0\r\nFolder=/\r\nOrderInTree=0\r\nExternal=0\r\nApp=Auto\r\n" +
            "[Устаревшая общая]\r\n" +
            "Connect=File=\"D:\\Stale\";\r\n" +
            "ID=99999999-9999-9999-9999-999999999999\r\n" +
            "OrderInList=0\r\nFolder=/\r\nOrderInTree=0\r\nExternal=1\r\nApp=Auto\r\n");

        try
        {
            var doc = BaseListService.LoadLocalDocument(localPath);
            Assert.Equal(2, doc.Sections.Count);
            Assert.Equal(1, BaseListService.RemoveExternalSections(doc));
            IbasesStore.Save(doc, localPath);

            var reloaded = BaseListService.LoadLocalDocument(localPath);
            var local = Assert.Single(reloaded.Sections);
            Assert.Equal("Локальная", local.Name);
            Assert.False(local.IsExternal);
        }
        finally
        {
            TryDelete(localPath);
        }
    }

    [Fact]
    public void ReplaceExternalFromCommonInfoBases_rewrites_local_cache_like_stock()
    {
        var localPath = TempV8i(
            "[Локальная]\r\n" +
            "Connect=File=\"D:\\Local\";\r\n" +
            "ID=11111111-1111-1111-1111-111111111111\r\n" +
            "OrderInList=0\r\nFolder=/\r\nOrderInTree=0\r\nExternal=0\r\nApp=Auto\r\n" +
            "[Старая общая]\r\n" +
            "Connect=File=\"D:\\Old\";\r\n" +
            "ID=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\r\n" +
            "OrderInList=0\r\nFolder=/\r\nOrderInTree=0\r\nExternal=1\r\nApp=Auto\r\n");

        var commonPath = TempV8i(
            "[Новая общая]\r\n" +
            "Connect=File=\"D:\\New\";\r\n" +
            "ID=bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\r\n" +
            "OrderInList=0\r\nFolder=/\r\nOrderInTree=0\r\nExternal=0\r\nApp=ThinClient\r\n");

        try
        {
            var doc = BaseListService.LoadLocalDocument(localPath);
            var added = BaseListService.ReplaceExternalFromCommonInfoBases(
                doc,
                [commonPath],
                timeoutMsPerFile: 2000,
                localPathToSkip: localPath);
            Assert.Equal(1, added);
            IbasesStore.Save(doc, localPath);

            var reloaded = BaseListService.LoadLocalDocument(localPath);
            Assert.Equal(2, reloaded.Sections.Count);
            Assert.Contains(reloaded.Sections, s =>
                s.Id.Equals("11111111-1111-1111-1111-111111111111", StringComparison.OrdinalIgnoreCase)
                && !s.IsExternal);
            Assert.Contains(reloaded.Sections, s =>
                s.Id.Equals("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb", StringComparison.OrdinalIgnoreCase)
                && s.IsExternal);
            Assert.DoesNotContain(reloaded.Sections, s =>
                s.Id.Equals("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", StringComparison.OrdinalIgnoreCase));
        }
        finally
        {
            TryDelete(localPath);
            TryDelete(commonPath);
        }
    }

    [Fact]
    public void ReplaceExternalFromCommonInfoBases_keeps_caller_cache_when_common_file_missing()
    {
        // Offline policy: do not commit a wipe when Append adds nothing — caller keeps prior External.
        var localPath = TempV8i(
            "[Локальная]\r\n" +
            "Connect=File=\"D:\\Local\";\r\n" +
            "ID=11111111-1111-1111-1111-111111111111\r\n" +
            "OrderInList=0\r\nFolder=/\r\nOrderInTree=0\r\nExternal=0\r\nApp=Auto\r\n" +
            "[Кэш общая]\r\n" +
            "Connect=File=\"D:\\Cached\";\r\n" +
            "ID=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\r\n" +
            "OrderInList=0\r\nFolder=/\r\nOrderInTree=0\r\nExternal=1\r\nApp=Auto\r\n");

        var missing = Path.Combine(Path.GetTempPath(), "ibases-missing-common-" + Guid.NewGuid().ToString("N") + ".v8i");

        try
        {
            var onDisk = BaseListService.LoadLocalDocument(localPath);
            Assert.Equal(2, onDisk.Sections.Count);

            var attempt = BaseListService.CloneDocument(onDisk);
            var added = BaseListService.ReplaceExternalFromCommonInfoBases(
                attempt,
                [missing],
                timeoutMsPerFile: 500,
                localPathToSkip: localPath);
            Assert.Equal(0, added);
            Assert.Single(attempt.Sections); // wiped in the attempt document only

            // Successful path would Save(attempt); on failure we must not — disk cache stays.
            var reloaded = BaseListService.LoadLocalDocument(localPath);
            Assert.Equal(2, reloaded.Sections.Count);
            Assert.Contains(reloaded.Sections, s => s.IsExternal);
        }
        finally
        {
            TryDelete(localPath);
        }
    }

    [Fact]
    public void AppendCommonInfoBases_skips_local_ibases_path_and_missing_files()
    {
        var localPath = TempV8i(
            "[A]\r\nConnect=File=\"D:\\A\";\r\nID=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\r\n" +
            "OrderInList=0\r\nFolder=/\r\nOrderInTree=0\r\nExternal=0\r\n");

        try
        {
            var doc = BaseListService.LoadLocalDocument(localPath);
            var added = BaseListService.AppendCommonInfoBases(
                doc,
                [localPath, Path.Combine(Path.GetTempPath(), "ibases-missing-" + Guid.NewGuid().ToString("N") + ".v8i")],
                timeoutMsPerFile: 500,
                localPathToSkip: localPath);

            Assert.Equal(0, added);
            Assert.Single(doc.Sections);
            Assert.False(doc.Sections[0].IsExternal);
        }
        finally
        {
            TryDelete(localPath);
        }
    }

    [Fact]
    public void TryWriteLinkFile_exports_single_section_with_opaque_keys()
    {
        var sourcePath = TempV8i(
            "[Демо]\r\n" +
            "Connect=File=\"D:\\Bases\\Demo\";\r\n" +
            "ID=cccccccc-cccc-cccc-cccc-cccccccccccc\r\n" +
            "OrderInList=1000\r\n" +
            "Folder=/Рабочие\r\n" +
            "OrderInTree=300\r\n" +
            "External=1\r\n" +
            "App=Auto\r\n" +
            "CustomOpaque=keep-me\r\n");
        var linkPath = Path.Combine(Path.GetTempPath(), "ibases-link-" + Guid.NewGuid().ToString("N") + ".v8i");

        try
        {
            var source = BaseListService.LoadLocalDocument(sourcePath);
            Assert.True(BaseListService.TryWriteLinkFile(
                source,
                "cccccccc-cccc-cccc-cccc-cccccccccccc",
                linkPath));

            var link = V8iParser.ParseFile(linkPath);
            var section = Assert.Single(link.Sections);
            Assert.Equal("Демо", section.Name);
            Assert.Equal(@"File=""D:\Bases\Demo"";", section.Connect);
            Assert.Equal("/", section.Folder);
            Assert.False(section.IsExternal);
            Assert.Equal("keep-me", section.Get("CustomOpaque"));
            Assert.Equal("cccccccc-cccc-cccc-cccc-cccccccccccc", section.Id);
        }
        finally
        {
            TryDelete(sourcePath);
            TryDelete(linkPath);
        }
    }

    [Fact]
    public void TryWriteLinkFile_rejects_groups()
    {
        var doc = V8iParser.Parse(
            "[G]\r\nID=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\r\nOrderInList=-1\r\nFolder=/\r\nOrderInTree=0\r\nExternal=0\r\n");
        var linkPath = Path.Combine(Path.GetTempPath(), "ibases-link-group-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            Assert.False(BaseListService.TryWriteLinkFile(doc, "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa", linkPath));
            Assert.False(File.Exists(linkPath));
        }
        finally
        {
            TryDelete(linkPath);
        }
    }

    private static string TempV8i(string content)
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-common-" + Guid.NewGuid().ToString("N") + ".v8i");
        File.WriteAllText(path, content);
        return path;
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch
        {
            // ignore
        }
    }
}
