using IBases.Models;
using IBases.Services;
using IBases.V8i;
using Xunit;

namespace IBases.Tests;

public class IbasesStoreTests
{
    [Fact]
    public void TryUpdate_rewrites_section_fields_and_preserves_unknown_keys()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-store-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            var doc = IbasesStore.Load(path);
            var id = doc.Sections.First(s => !s.IsGroup && !s.IsExternal).Id;

            Assert.True(IbasesStore.TryUpdate(id, section =>
            {
                section.Name = "Demo Renamed (1 2)";
                section.Set("Connect", V8iSection.NormalizeConnectValue("File=\"D:\\Bases\\Demo\""));
                section.Set("App", V8iSection.FormatApp(ClientAppMode.ThickClient));
                section.Set("ClientConnectionSpeed", "Low");
            }, path));

            var round = IbasesStore.Load(path);
            var section = IbasesStore.FindById(round, id);
            Assert.NotNull(section);
            Assert.Equal("Demo Renamed (1 2)", section!.Name);
            Assert.Equal(ClientAppMode.ThickClient, section.AppMode);
            Assert.Equal(ClientConnectionSpeed.Low, section.ConnectionSpeed);
            Assert.Equal("keep-me", section.Get("CustomOpaque"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void ResolveLowSpeed_uses_only_v8i_ClientConnectionSpeed()
    {
        Assert.True(LaunchBuilder.ResolveLowSpeed(ClientConnectionSpeed.Low));
        Assert.False(LaunchBuilder.ResolveLowSpeed(ClientConnectionSpeed.Normal));
        Assert.False(LaunchBuilder.ResolveLowSpeed(ClientConnectionSpeed.Unspecified));
    }

    [Fact]
    public void TryAddGroup_and_TryAddBase_append_local_sections()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-add-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            var groupId = IbasesStore.TryAddGroup("Новая группа", "/", path);
            Assert.False(string.IsNullOrWhiteSpace(groupId));

            var baseId = IbasesStore.TryAddBase(
                "Новая база",
                ConnectInfo.FormatFile(@"D:\Bases\New"),
                "/Новая группа",
                path: path);
            Assert.False(string.IsNullOrWhiteSpace(baseId));

            var doc = IbasesStore.Load(path);
            var group = IbasesStore.FindById(doc, groupId!);
            var infoBase = IbasesStore.FindById(doc, baseId!);
            Assert.NotNull(group);
            Assert.True(group!.IsGroup);
            Assert.Equal(-1, group.OrderInList);
            Assert.Equal("0", group.Get("External"));

            Assert.NotNull(infoBase);
            Assert.False(infoBase!.IsGroup);
            Assert.Equal("0", infoBase.Get("External"));
            Assert.Equal("/Новая группа", infoBase.Folder);
            Assert.Contains("File=", infoBase.Connect, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("Auto", infoBase.Get("App"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryUpdate_writes_stock_DisableLocalSpeechToText_and_strips_legacy_switch()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-speech-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            var id = IbasesStore.Load(path).Sections.First(s => !s.IsGroup && !s.IsExternal).Id;
            Assert.True(IbasesStore.TryUpdate(id, section =>
            {
                section.Set("AdditionalParameters", "/Debug /DisableLocalSpeech");
                section.Set("DisableLocalSpeechToText", V8iSection.FormatDisableLocalSpeechToText(true));
                section.Set("AdditionalParameters", "/Debug");
            }, path));

            var section = IbasesStore.FindById(IbasesStore.Load(path), id);
            Assert.NotNull(section);
            Assert.True(section!.DisableLocalSpeechToText);
            Assert.Equal("/Debug", section.AdditionalParameters);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void ConnectInfo_formats_roundtrip_file_server_web()
    {
        Assert.True(ConnectInfo.TryParse(ConnectInfo.FormatFile(@"D:\1C8\Base"), out var file));
        Assert.Equal(ConnectInfo.ConnectKind.File, file.Kind);
        Assert.Equal(@"D:\1C8\Base", file.FilePath);

        Assert.True(ConnectInfo.TryParse(ConnectInfo.FormatServer("Srv", "Ref1"), out var srv));
        Assert.Equal(ConnectInfo.ConnectKind.Server, srv.Kind);
        Assert.Equal("Srv", srv.Server);
        Assert.Equal("Ref1", srv.Ref);

        Assert.True(ConnectInfo.TryParse(ConnectInfo.FormatWeb("https://example.com/ib"), out var web));
        Assert.Equal(ConnectInfo.ConnectKind.Web, web.Kind);
        Assert.Equal("https://example.com/ib", web.WebUrl);
    }

    [Fact]
    public void TryRemove_deletes_base_keeps_others_and_writes_crlf()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-del-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            Assert.True(IbasesStore.TryRemove("cccccccc-cccc-cccc-cccc-cccccccccccc", path));

            var doc = IbasesStore.Load(path);
            Assert.Null(IbasesStore.FindById(doc, "cccccccc-cccc-cccc-cccc-cccccccccccc"));
            Assert.NotNull(IbasesStore.FindById(doc, "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
            Assert.NotNull(IbasesStore.FindById(doc, "dddddddd-dddd-dddd-dddd-dddddddddddd"));

            var text = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(path), 3,
                File.ReadAllBytes(path).Length - 3);
            Assert.Contains("\r\n", text);
            Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryRemove_group_removes_nested_entries()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-delg-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            Assert.True(IbasesStore.TryRemove("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb", path));

            var doc = IbasesStore.Load(path);
            Assert.Null(IbasesStore.FindById(doc, "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"));
            Assert.Null(IbasesStore.FindById(doc, "cccccccc-cccc-cccc-cccc-cccccccccccc"));
            Assert.NotNull(IbasesStore.FindById(doc, "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"));
            Assert.NotNull(IbasesStore.FindById(doc, "dddddddd-dddd-dddd-dddd-dddddddddddd"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryRemove_refuses_external()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-delext-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            Assert.False(IbasesStore.TryRemove("dddddddd-dddd-dddd-dddd-dddddddddddd", path));
            Assert.NotNull(IbasesStore.FindById(IbasesStore.Load(path), "dddddddd-dddd-dddd-dddd-dddddddddddd"));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryMoveToFolder_moves_base_under_group()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-moveb-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            // External base sits under /Рабочие базы; move demo (under subgroup) to root group.
            Assert.True(IbasesStore.TryMoveToFolder(
                "cccccccc-cccc-cccc-cccc-cccccccccccc",
                "/Рабочие базы",
                path));

            var demo = IbasesStore.FindById(IbasesStore.Load(path), "cccccccc-cccc-cccc-cccc-cccccccccccc");
            Assert.NotNull(demo);
            Assert.Equal("/Рабочие базы", demo!.Folder);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryMoveToFolder_moves_group_and_rewrites_nested_paths()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-moveg-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            // Move subgroup to root.
            Assert.True(IbasesStore.TryMoveToFolder(
                "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb",
                "/",
                path));

            var doc = IbasesStore.Load(path);
            var sub = IbasesStore.FindById(doc, "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
            Assert.NotNull(sub);
            Assert.Equal("/", sub!.Folder);

            var demo = IbasesStore.FindById(doc, "cccccccc-cccc-cccc-cccc-cccccccccccc");
            Assert.NotNull(demo);
            Assert.Equal("/Подгруппа", demo!.Folder);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryMoveToFolder_refuses_group_into_own_descendant()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-movebad-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            Assert.False(IbasesStore.TryMoveToFolder(
                "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
                "/Рабочие базы/Подгруппа",
                path));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void ListFolderChoices_includes_root_and_groups()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-folders-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            var choices = IbasesStore.ListFolderChoices(path);
            Assert.Contains(choices, c => c.Path == "/");
            Assert.Contains(choices, c => c.Path == "/Рабочие базы");
            Assert.Contains(choices, c => c.Path == "/Рабочие базы/Подгруппа");
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryUpdateGroup_renames_and_moves_in_one_write()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-updgrp-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            Assert.True(IbasesStore.TryUpdateGroup(
                "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb",
                "Новая подгруппа",
                "/",
                path));

            var doc = IbasesStore.Load(path);
            var sub = IbasesStore.FindById(doc, "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
            Assert.NotNull(sub);
            Assert.Equal("Новая подгруппа", sub!.Name);
            Assert.Equal("/", sub.Folder);

            var demo = IbasesStore.FindById(doc, "cccccccc-cccc-cccc-cccc-cccccccccccc");
            Assert.NotNull(demo);
            Assert.Equal("/Новая подгруппа", demo!.Folder);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryRenameGroup_updates_name_and_nested_folder_paths()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-rengrp-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            Assert.True(IbasesStore.TryRenameGroup(
                "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
                "Базы для разработки и тестирования",
                path));

            var doc = IbasesStore.Load(path);
            var root = IbasesStore.FindById(doc, "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
            Assert.NotNull(root);
            Assert.Equal("Базы для разработки и тестирования", root!.Name);

            var childGroup = IbasesStore.FindById(doc, "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
            Assert.NotNull(childGroup);
            Assert.Equal("/Базы для разработки и тестирования", childGroup!.Folder);

            var demo = IbasesStore.FindById(doc, "cccccccc-cccc-cccc-cccc-cccccccccccc");
            Assert.NotNull(demo);
            Assert.Equal("/Базы для разработки и тестирования/Подгруппа", demo!.Folder);

            var external = IbasesStore.FindById(doc, "dddddddd-dddd-dddd-dddd-dddddddddddd");
            Assert.NotNull(external);
            Assert.Equal("/Базы для разработки и тестирования", external!.Folder);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryRemove_on_prd_copy_keeps_crlf_and_parseable()
    {
        var prd = FindRepoFile("PRD", "ibases.v8i");
        Assert.True(File.Exists(prd), "PRD/ibases.v8i missing");

        var path = Path.Combine(Path.GetTempPath(), "ibases-prd-del-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(prd, path, overwrite: true);
            var before = IbasesStore.Load(path);
            var victim = before.Sections.First(s => !s.IsGroup && !s.IsExternal && !string.IsNullOrEmpty(s.Id));
            var victimId = victim.Id;
            var countBefore = before.Sections.Count;

            Assert.True(IbasesStore.TryRemove(victimId, path));

            var bytes = File.ReadAllBytes(path);
            Assert.Equal(0xEF, bytes[0]);
            var text = System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            Assert.Contains("\r\n", text);
            Assert.DoesNotContain("\n", text.Replace("\r\n", ""));
            Assert.DoesNotContain("\n]\r\n", text.Replace("\r\n", "\n"));

            var after = IbasesStore.Load(path);
            Assert.Null(IbasesStore.FindById(after, victimId));
            Assert.Equal(countBefore - 1, after.Sections.Count);
            Assert.All(after.Sections, s => Assert.False(string.IsNullOrWhiteSpace(s.Name)));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void Writer_uses_crlf_and_repairs_truncated_section_header()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-repair-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            var corrupt =
                "[База (File=\"D:\\A\";)]\r\n" +
                "Connect=File=\"D:\\A\";\r\n" +
                "ID=11111111-1111-1111-1111-111111111111\r\n" +
                "OrderInList=0\r\n" +
                "Folder=/\r\n" +
                "OrderInTree=0\r\n" +
                "External=0\r\n" +
                "]\r\n" +
                "ID=22222222-2222-2222-2222-222222222222\r\n" +
                "OrderInList=-1\r\n" +
                "Folder=/\r\n" +
                "OrderInTree=0\r\n" +
                "External=0\r\n";
            File.WriteAllText(path, corrupt, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));

            Assert.True(IbasesStore.TryRepair(path));

            var bytes = File.ReadAllBytes(path);
            Assert.Equal(0xEF, bytes[0]);
            var text = System.Text.Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
            Assert.DoesNotContain("\n]\r\n", text.Replace("\r\n", "\n"));
            Assert.Contains("\r\n", text);
            Assert.DoesNotContain("\n", text.Replace("\r\n", ""));

            var doc = IbasesStore.Load(path);
            Assert.Equal(2, doc.Sections.Count);
            Assert.False(doc.Sections[0].IsGroup);
            Assert.Equal("11111111-1111-1111-1111-111111111111", doc.Sections[0].Id);
            Assert.True(doc.Sections[1].IsGroup);
            Assert.Equal("22222222-2222-2222-2222-222222222222", doc.Sections[1].Id);
            Assert.Equal("Группа", doc.Sections[1].Name);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void IsNameTaken_covers_groups_and_bases_case_insensitive()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-name-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            Assert.True(IbasesStore.IsNameTaken("Демо база", path: path));
            Assert.True(IbasesStore.IsNameTaken("демо база", path: path));
            Assert.True(IbasesStore.IsNameTaken("Рабочие базы", path: path));
            Assert.False(IbasesStore.IsNameTaken("Демо база", excludeId: "cccccccc-cccc-cccc-cccc-cccccccccccc", path: path));
            Assert.False(IbasesStore.IsNameTaken("Совсем новое имя", path: path));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryAdd_rejects_duplicate_section_name()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-dupname-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            Assert.Null(IbasesStore.TryAddGroup("Демо база", "/", path));
            Assert.Null(IbasesStore.TryAddBase(
                "Рабочие базы",
                ConnectInfo.FormatFile(@"D:\Bases\Other"),
                "/",
                path: path));

            Assert.False(IbasesStore.TryUpdateGroup(
                "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb",
                "Демо база",
                "/",
                path));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void FindNameByConnect_finds_other_section_and_allows_self()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-dupconn-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(
                Path.Combine(AppContext.BaseDirectory, "Fixtures", "ibases.minimal.v8i"),
                path,
                overwrite: true);

            var connect = ConnectInfo.FormatFile(@"D:\Bases\Demo");
            Assert.Equal("Демо база", IbasesStore.FindNameByConnect(connect, path: path));
            Assert.Null(IbasesStore.FindNameByConnect(
                connect,
                excludeId: "cccccccc-cccc-cccc-cccc-cccccccccccc",
                path: path));
            Assert.Null(IbasesStore.FindNameByConnect(
                ConnectInfo.FormatFile(@"D:\Bases\Missing"),
                path: path));

            // Duplicate Connect is allowed after UI confirmation.
            var id = IbasesStore.TryAddBase(
                "Копия демо",
                connect,
                "/",
                path: path);
            Assert.False(string.IsNullOrWhiteSpace(id));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryApplyOrder_rewrites_OrderInTree_among_folder_peers()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-order-tree-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.WriteAllText(path,
                "[G]\r\nID=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\r\nOrderInList=-1\r\nFolder=/\r\nOrderInTree=100\r\nExternal=0\r\n" +
                "[A]\r\nConnect=File=\"D:\\A\";\r\nID=bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\r\nOrderInList=1000\r\nFolder=/\r\nOrderInTree=200\r\nExternal=0\r\nApp=Auto\r\n" +
                "[B]\r\nConnect=File=\"D:\\B\";\r\nID=cccccccc-cccc-cccc-cccc-cccccccccccc\r\nOrderInList=2000\r\nFolder=/\r\nOrderInTree=300\r\nExternal=0\r\nApp=Auto\r\n",
                new System.Text.UTF8Encoding(true));

            Assert.True(IbasesStore.TryApplyOrder(
                [
                    "cccccccc-cccc-cccc-cccc-cccccccccccc",
                    "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb",
                    "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"
                ],
                treeMode: true,
                path: path));

            var doc = IbasesStore.Load(path);
            Assert.Equal(1024, IbasesStore.FindById(doc, "cccccccc-cccc-cccc-cccc-cccccccccccc")!.OrderInTree);
            Assert.Equal(2048, IbasesStore.FindById(doc, "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb")!.OrderInTree);
            Assert.Equal(3072, IbasesStore.FindById(doc, "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")!.OrderInTree);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryApplyOrder_rewrites_OrderInList_for_all_bases()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-order-list-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.WriteAllText(path,
                "[G]\r\nID=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\r\nOrderInList=-1\r\nFolder=/\r\nOrderInTree=100\r\nExternal=0\r\n" +
                "[A]\r\nConnect=File=\"D:\\A\";\r\nID=bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\r\nOrderInList=1000\r\nFolder=/\r\nOrderInTree=200\r\nExternal=0\r\nApp=Auto\r\n" +
                "[B]\r\nConnect=File=\"D:\\B\";\r\nID=cccccccc-cccc-cccc-cccc-cccccccccccc\r\nOrderInList=2000\r\nFolder=/G\r\nOrderInTree=300\r\nExternal=0\r\nApp=Auto\r\n",
                new System.Text.UTF8Encoding(true));

            Assert.True(IbasesStore.TryApplyOrder(
                [
                    "cccccccc-cccc-cccc-cccc-cccccccccccc",
                    "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"
                ],
                treeMode: false,
                path: path));

            var doc = IbasesStore.Load(path);
            Assert.Equal(1024, IbasesStore.FindById(doc, "cccccccc-cccc-cccc-cccc-cccccccccccc")!.OrderInList);
            Assert.Equal(2048, IbasesStore.FindById(doc, "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb")!.OrderInList);
            Assert.Equal(-1, IbasesStore.FindById(doc, "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa")!.OrderInList);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void TryApplyOrder_list_mode_ignores_External_sections()
    {
        // B4: External=1 must not participate in local OrderInList rewrite.
        var path = Path.Combine(Path.GetTempPath(), "ibases-order-ext-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.WriteAllText(path,
                "[A]\r\nConnect=File=\"D:\\A\";\r\nID=bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\r\n" +
                "OrderInList=1000\r\nFolder=/\r\nOrderInTree=100\r\nExternal=0\r\nApp=Auto\r\n" +
                "[B]\r\nConnect=File=\"D:\\B\";\r\nID=cccccccc-cccc-cccc-cccc-cccccccccccc\r\n" +
                "OrderInList=2000\r\nFolder=/\r\nOrderInTree=200\r\nExternal=0\r\nApp=Auto\r\n" +
                "[Ext]\r\nConnect=File=\"D:\\Ext\";\r\nID=dddddddd-dddd-dddd-dddd-dddddddddddd\r\n" +
                "OrderInList=3000\r\nFolder=/\r\nOrderInTree=300\r\nExternal=1\r\nApp=Auto\r\n",
                new System.Text.UTF8Encoding(true));

            Assert.True(IbasesStore.TryApplyOrder(
                [
                    "cccccccc-cccc-cccc-cccc-cccccccccccc",
                    "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"
                ],
                treeMode: false,
                path: path));

            var doc = IbasesStore.Load(path);
            Assert.Equal(1024, IbasesStore.FindById(doc, "cccccccc-cccc-cccc-cccc-cccccccccccc")!.OrderInList);
            Assert.Equal(2048, IbasesStore.FindById(doc, "bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb")!.OrderInList);
            Assert.Equal(3000, IbasesStore.FindById(doc, "dddddddd-dddd-dddd-dddd-dddddddddddd")!.OrderInList);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void ReadInfoBaseSections_skips_groups_and_empty_files()
    {
        var linkPath = Path.Combine(Path.GetTempPath(), "ibases-read-link-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.WriteAllText(linkPath,
                "[G]\r\nID=aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa\r\nOrderInList=-1\r\nFolder=/\r\nOrderInTree=0\r\nExternal=0\r\n" +
                "[Demo]\r\nConnect=File=\"D:\\Bases\\Demo\";\r\nID=bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\r\n" +
                "OrderInList=0\r\nFolder=/\r\nOrderInTree=0\r\nExternal=1\r\nApp=ThinClient\r\nCustomOpaque=keep-me\r\n");

            var sections = IbasesStore.ReadInfoBaseSections(linkPath);
            var section = Assert.Single(sections);
            Assert.Equal("Demo", section.Name);
            Assert.Equal("keep-me", section.Get("CustomOpaque"));

            Assert.Empty(IbasesStore.ReadInfoBaseSections(
                Path.Combine(Path.GetTempPath(), "ibases-missing-" + Guid.NewGuid().ToString("N") + ".v8i")));
        }
        finally
        {
            if (File.Exists(linkPath)) File.Delete(linkPath);
        }
    }

    [Fact]
    public void TryAddBase_from_link_copies_opaque_keys_as_local()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-import-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.WriteAllText(path, "");
            var source = new V8iSection { Name = "FromLink" };
            source.Set("Connect", "File=\"D:\\Link\\Base\";");
            source.Set("ID", "cccccccc-cccc-cccc-cccc-cccccccccccc");
            source.Set("External", "1");
            source.Set("Folder", "/Somewhere");
            source.Set("App", "ThinClient");
            source.Set("CustomOpaque", "keep-me");
            source.Set("AdditionalParameters", "/Debug");

            var id = IbasesStore.TryAddBase(
                "Imported",
                "File=\"D:\\Link\\Base\";",
                "/",
                section =>
                {
                    IbasesStore.CopyLinkSourceKeys(source, section);
                    section.Set("App", "Auto");
                    section.Set("WA", "1");
                    section.Set("Version", "8.3");
                },
                path);

            Assert.False(string.IsNullOrEmpty(id));
            var added = IbasesStore.FindById(IbasesStore.Load(path), id!);
            Assert.NotNull(added);
            Assert.Equal("Imported", added!.Name);
            Assert.False(added.IsExternal);
            Assert.Equal("/", added.Folder);
            Assert.NotEqual("cccccccc-cccc-cccc-cccc-cccccccccccc", added.Id);
            Assert.Equal("keep-me", added.Get("CustomOpaque"));
            Assert.Equal("/Debug", added.AdditionalParameters);
            Assert.Equal(ClientAppMode.Auto, added.AppMode);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    private static string FindRepoFile(params string[] parts)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(new[] { dir.FullName }.Concat(parts).ToArray());
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        return Path.Combine(parts);
    }
}
