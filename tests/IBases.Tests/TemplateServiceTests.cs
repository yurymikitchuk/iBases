using IBases.Services;
using Xunit;

namespace IBases.Tests;

public class TemplateServiceTests
{
    [Fact]
    public void ParseManifestText_reads_cf_and_dt_sections_with_Catalog_ru()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ibases-mft-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var cf = Path.Combine(dir, "1cv8.cf");
            var dt = Path.Combine(dir, "1cv8.dt");
            File.WriteAllText(cf, "cf");
            File.WriteAllText(dt, "dt");

            var mft =
                "Vendor=Фирма \"1С\"\n" +
                "Name=УправлениеТорговлей\n" +
                "Version=11.1.3.6\n" +
                "AppVersion=8.3\n" +
                "[Config1]\n" +
                "Catalog_ru=1С:Управление торговлей/Управление торговлей\n" +
                "Destination=1C\\Trade\n" +
                "Source=1cv8.cf\n" +
                "[Config2]\n" +
                "Catalog_ru=1С:Управление торговлей/Управление торговлей (демо)\n" +
                "Destination=1C\\DemoTrd\n" +
                "Source=1cv8.dt\n" +
                "[Update]\n" +
                "Source=1cv8.cfu\n";

            var items = TemplateService.ParseManifestText(mft, dir, Path.Combine(dir, "1cv8.mft"));
            Assert.Equal(2, items.Count);

            Assert.Equal("1С:Управление торговлей", items[0].GroupTitle);
            Assert.Equal("Управление торговлей", items[0].Title);
            Assert.Equal("11.1.3.6", items[0].Version);
            Assert.Equal("1C\\Trade", items[0].Destination);
            Assert.EndsWith("1cv8.cf", items[0].SourcePath, StringComparison.OrdinalIgnoreCase);
            Assert.Equal("конфигурация", items[0].KindLabel);

            Assert.Equal("Управление торговлей (демо)", items[1].Title);
            Assert.Equal("демо", items[1].KindLabel);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }

    [Fact]
    public void ParseManifestText_skips_missing_source_files()
    {
        var dir = Path.Combine(Path.GetTempPath(), "ibases-mft-miss-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var mft = "[X]\nCatalog=A/B\nSource=missing.cf\n";
            var items = TemplateService.ParseManifestText(mft, dir);
            Assert.Empty(items);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { /* ignore */ }
        }
    }
}
