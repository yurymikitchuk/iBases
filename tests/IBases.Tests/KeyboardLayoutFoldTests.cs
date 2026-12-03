using IBases.Services;
using Xunit;

namespace IBases.Tests;

public class KeyboardLayoutFoldTests
{
    [Fact]
    public void Matches_en_query_finds_russian_title()
    {
        // "Бухгалтерия" typed on EN layout
        Assert.True(KeyboardLayoutFold.Matches("Бухгалтерия", ",e[ufknthbz"));
    }

    [Fact]
    public void Matches_direct_substring_still_works()
    {
        Assert.True(KeyboardLayoutFold.Matches("Бухгалтерия", "бух"));
        Assert.True(KeyboardLayoutFold.Matches("Demo Base", "demo"));
    }

    [Fact]
    public void Matches_ru_query_finds_latin_text()
    {
        // "test" typed on RU layout → "еуые"
        Assert.True(KeyboardLayoutFold.Matches("test path", "еуые"));
    }

    [Fact]
    public void Matches_is_case_insensitive()
    {
        Assert.True(KeyboardLayoutFold.Matches("Бухгалтерия", ",E[UFKNTHBZ"));
        Assert.Equal("БУХГАЛТЕРИЯ", KeyboardLayoutFold.SwapLayout("<E{UFKNTHBZ"));
    }

    [Theory]
    [InlineData(null, "a")]
    [InlineData("", "a")]
    [InlineData("abc", null)]
    [InlineData("abc", "")]
    [InlineData("abc", "   ")]
    public void Matches_empty_or_null_is_false(string? text, string? query)
        => Assert.False(KeyboardLayoutFold.Matches(text, query));

    [Fact]
    public void SwapLayout_en_to_ru_and_back()
    {
        const string en = ",e[ufknthbz";
        const string ru = "бухгалтерия";
        Assert.Equal(ru, KeyboardLayoutFold.SwapLayout(en));
        Assert.Equal(en, KeyboardLayoutFold.SwapLayout(ru));
    }
}
