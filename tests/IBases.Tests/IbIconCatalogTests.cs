using IBases.Services;
using Xunit;

namespace IBases.Tests;

public class IbIconCatalogTests
{
    [Fact]
    public void ResolvePackUri_null_or_empty_is_default_database()
    {
        Assert.Equal(IbIconCatalog.DefaultPackUri, IbIconCatalog.ResolvePackUri(null));
        Assert.Equal(IbIconCatalog.DefaultPackUri, IbIconCatalog.ResolvePackUri(""));
        Assert.Equal(IbIconCatalog.DefaultPackUri, IbIconCatalog.ResolvePackUri("   "));
    }

    [Fact]
    public void ResolvePackUri_known_key_points_to_IbIcons()
    {
        var uri = IbIconCatalog.ResolvePackUri("Бухгалтерия");
        Assert.Contains("Assets/IbIcons/Бухгалтерия.png", uri, StringComparison.Ordinal);
        Assert.StartsWith("pack://application:,,,/", uri, StringComparison.Ordinal);
    }

    [Fact]
    public void ResolvePackUri_unknown_key_falls_back_to_default()
    {
        Assert.Equal(IbIconCatalog.DefaultPackUri, IbIconCatalog.ResolvePackUri("NoSuchIcon"));
    }

    [Fact]
    public void Pack_has_expected_count_and_unique_keys()
    {
        Assert.Equal(18, IbIconCatalog.Pack.Count);
        Assert.Equal(IbIconCatalog.Pack.Count,
            IbIconCatalog.Pack.Select(e => e.Key).Distinct(StringComparer.OrdinalIgnoreCase).Count());
    }

    [Fact]
    public void IsKnownKey_accepts_default_and_pack()
    {
        Assert.True(IbIconCatalog.IsKnownKey(null));
        Assert.True(IbIconCatalog.IsKnownKey("Склад"));
        Assert.True(IbIconCatalog.IsKnownKey("Маркетинг"));
        Assert.True(IbIconCatalog.IsKnownKey("Финансы"));
        Assert.True(IbIconCatalog.IsKnownKey("Подсистема"));
        Assert.True(IbIconCatalog.IsKnownKey(IbIconCatalog.LegacySubsystemKey));
        Assert.False(IbIconCatalog.IsKnownKey("xyz"));
    }

    [Fact]
    public void ResolvePackUri_legacy_subsystem_key_maps_to_Подсистема()
    {
        var uri = IbIconCatalog.ResolvePackUri(IbIconCatalog.LegacySubsystemKey);
        Assert.Contains("Assets/IbIcons/Подсистема.png", uri, StringComparison.Ordinal);
        Assert.Equal("Подсистема", IbIconCatalog.CanonicalKey(IbIconCatalog.LegacySubsystemKey));
    }
}
