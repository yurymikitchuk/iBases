using IBases.Services;
using Xunit;

namespace IBases.Tests;

public class InfoBaseCacheServiceTests
{
    [Theory]
    [InlineData(0, "0 Б")]
    [InlineData(500, "500 Б")]
    [InlineData(1024, "1 КБ")]
    [InlineData(1536, "1,5 КБ")]
    [InlineData(1048576, "1 МБ")]
    public void FormatSize_uses_ru_units(long bytes, string expected)
        => Assert.Equal(expected, InfoBaseCacheService.FormatSize(bytes));

    [Fact]
    public void Enumerate_empty_id_returns_empty()
    {
        Assert.Empty(InfoBaseCacheService.EnumerateLocalDirs(null));
        Assert.Empty(InfoBaseCacheService.EnumerateLocalDirs("  "));
        Assert.Empty(InfoBaseCacheService.EnumerateRoamingDirs(""));
    }

    [Fact]
    public void Clear_missing_id_deletes_nothing()
    {
        var (deleted, error) = InfoBaseCacheService.Clear(
            "00000000-0000-0000-0000-00000000dead",
            clearLocal: true,
            clearRoaming: true);
        Assert.Equal(0, deleted);
        Assert.Null(error);
    }
}
