using IBases.Services;
using IBases.V8i;
using Xunit;

namespace IBases.Tests;

public class V8iRoundTripTests
{
    private static string Fixture(string name)
        => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    [Fact]
    public void Parse_minimal_fixture_reads_groups_and_bases()
    {
        var doc = V8iParser.ParseFile(Fixture("ibases.minimal.v8i"));

        Assert.Equal(4, doc.Sections.Count);
        Assert.True(doc.Sections[0].IsGroup);
        Assert.Equal("Рабочие базы", doc.Sections[0].DisplayName);
        Assert.False(doc.Sections[2].IsGroup);
        Assert.Equal(@"File=""D:\Bases\Demo""", doc.Sections[2].Connect.TrimEnd(';'));
        Assert.Equal("keep-me", doc.Sections[2].Get("CustomOpaque"));
        Assert.True(doc.Sections[3].IsExternal);
        Assert.Equal("Внешняя база (Srvr=\"SRV\";Ref=\"Ext\")", doc.Sections[3].DisplayName);
    }

    [Fact]
    public void Write_then_parse_preserves_keys_and_order()
    {
        var original = V8iParser.ParseFile(Fixture("ibases.minimal.v8i"));
        var text = V8iWriter.WriteToString(original);
        var round = V8iParser.Parse(text);

        Assert.Equal(original.Sections.Count, round.Sections.Count);
        for (var i = 0; i < original.Sections.Count; i++)
        {
            Assert.Equal(original.Sections[i].Name, round.Sections[i].Name);
            Assert.Equal(original.Sections[i].Entries.Count, round.Sections[i].Entries.Count);
            for (var j = 0; j < original.Sections[i].Entries.Count; j++)
            {
                Assert.Equal(original.Sections[i].Entries[j].Key, round.Sections[i].Entries[j].Key);
                Assert.Equal(original.Sections[i].Entries[j].Value, round.Sections[i].Entries[j].Value);
            }
        }
    }

    [Fact]
    public void WriteFile_emits_utf8_bom()
    {
        var doc = V8iParser.ParseFile(Fixture("ibases.minimal.v8i"));
        var path = Path.Combine(Path.GetTempPath(), "ibases-test-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            V8iWriter.WriteFile(path, doc);
            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length >= 3);
            Assert.Equal(0xEF, bytes[0]);
            Assert.Equal(0xBB, bytes[1]);
            Assert.Equal(0xBF, bytes[2]);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void DetectEncoding_utf8_without_bom_cyrillic_stays_utf8()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-utf8nb-" + Guid.NewGuid().ToString("N") + ".v8i");
        var utf8NoBom = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        try
        {
            var title = "БазаТест";
            var body =
                "[" + title + "]\r\nConnect=File=\"D:\\Bases\\Demo\";\r\n" +
                "ID=bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\r\n" +
                "OrderInList=1000\r\nFolder=/\r\nOrderInTree=100\r\nExternal=0\r\nApp=Auto\r\n";
            File.WriteAllText(path, body, utf8NoBom);

            var encoding = V8iParser.DetectEncoding(path);
            Assert.Equal(65001, encoding.CodePage);
            Assert.Empty(encoding.GetPreamble());

            var doc = V8iParser.ParseFile(path);
            Assert.Equal(title, doc.Sections[0].Name);
            V8iWriter.WriteFile(path, doc);

            var after = V8iParser.DetectEncoding(path);
            Assert.Equal(65001, after.CodePage);
            Assert.Empty(after.GetPreamble());
            Assert.Equal(title, V8iParser.ParseFile(path).Sections[0].Name);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void LoadRepaired_returns_document_without_rewrite_when_clean()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-loadrep-" + Guid.NewGuid().ToString("N") + ".v8i");
        try
        {
            File.Copy(Fixture("ibases.minimal.v8i"), path, overwrite: true);
            var before = File.ReadAllBytes(path);
            var doc = IbasesStore.LoadRepaired(path, out var rewritten);
            Assert.False(rewritten);
            Assert.True(doc.Sections.Count >= 2);
            Assert.True(before.AsSpan().SequenceEqual(File.ReadAllBytes(path)));
            Assert.False(IbasesStore.TryRepair(path));
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void WriteFile_preserves_ansi_encoding_without_bom()
    {
        // B5: stock lists without BOM stay ANSI (Encoding.Default), Cyrillic must survive rewrite.
        var path = Path.Combine(Path.GetTempPath(), "ibases-ansi-" + Guid.NewGuid().ToString("N") + ".v8i");
        var ansi = System.Text.Encoding.Default;
        try
        {
            var title = "БазаТест";
            var body =
                "[" + title + "]\r\nConnect=File=\"D:\\Bases\\Demo\";\r\n" +
                "ID=bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\r\n" +
                "OrderInList=1000\r\nFolder=/\r\nOrderInTree=100\r\nExternal=0\r\nApp=Auto\r\n";
            File.WriteAllText(path, body, ansi);

            var encoding = V8iParser.DetectEncoding(path);
            Assert.Equal(ansi.CodePage, encoding.CodePage);
            Assert.False(encoding.GetPreamble().Length > 0 && encoding.CodePage == 65001);

            var doc = V8iParser.ParseFile(path);
            Assert.Equal(title, doc.Sections[0].Name);

            doc.Sections[0].Set("App", "ThinClient");
            V8iWriter.WriteFile(path, doc);

            Assert.Equal(ansi.CodePage, V8iParser.DetectEncoding(path).CodePage);
            var round = V8iParser.ParseFile(path);
            Assert.Equal(title, round.Sections[0].Name);
            Assert.Equal("ThinClient", round.Sections[0].Get("App"));
            var bytes = File.ReadAllBytes(path);
            Assert.False(bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void WriteFile_preserves_utf16_le_bom()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-utf16-" + Guid.NewGuid().ToString("N") + ".v8i");
        var utf16 = new System.Text.UnicodeEncoding(bigEndian: false, byteOrderMark: true);
        try
        {
            var body =
                "[База]\r\nConnect=File=\"D:\\Bases\\Demo\";\r\n" +
                "ID=bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb\r\n" +
                "OrderInList=1000\r\nFolder=/\r\nOrderInTree=100\r\nExternal=0\r\nApp=Auto\r\n";
            File.WriteAllText(path, body, utf16);

            var doc = V8iParser.ParseFile(path);
            Assert.Equal("База", doc.Sections[0].Name);
            V8iWriter.WriteFile(path, doc);

            var bytes = File.ReadAllBytes(path);
            Assert.True(bytes.Length >= 2);
            Assert.Equal(0xFF, bytes[0]);
            Assert.Equal(0xFE, bytes[1]);
            Assert.Equal("База", V8iParser.ParseFile(path).Sections[0].Name);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void BuildTree_nests_by_folder_and_marks_external()
    {
        var doc = V8iParser.ParseFile(Fixture("ibases.minimal.v8i"));
        var roots = BaseListService.BuildTree(doc);

        Assert.Single(roots);
        var work = roots[0];
        Assert.Equal("Рабочие базы", work.Title);
        Assert.True(work.IsGroup);

        var sub = Assert.Single(work.Children, c => c.Title == "Подгруппа");
        Assert.True(sub.IsGroup);
        var demo = Assert.Single(sub.Children);
        Assert.Equal("Демо база", demo.Title);
        Assert.False(demo.IsExternal);

        var ext = Assert.Single(work.Children, c => c.Title == "Внешняя база (Srvr=\"SRV\";Ref=\"Ext\")");
        Assert.True(ext.IsExternal);
        Assert.Equal("Внешняя база (Srvr=\"SRV\";Ref=\"Ext\")", ext.DisplayLine);
        Assert.Contains("Srvr=", ext.ConnectString);
    }

    [Fact]
    public void Parse_real_user_ibases_if_present()
    {
        var path = V8iDocument.DefaultLocalPath;
        if (!File.Exists(path))
            return; // skip on machines without 1C list

        var doc = V8iParser.ParseFile(path);
        Assert.NotEmpty(doc.Sections);

        var text = V8iWriter.WriteToString(doc);
        var round = V8iParser.Parse(text);
        Assert.Equal(doc.Sections.Count, round.Sections.Count);

        var tree = BaseListService.BuildTree(doc);
        Assert.NotEmpty(tree);
    }
}
