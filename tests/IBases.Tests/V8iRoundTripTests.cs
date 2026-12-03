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
