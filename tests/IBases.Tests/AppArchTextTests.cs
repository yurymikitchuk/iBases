using IBases.Models;
using Xunit;

namespace IBases.Tests;

public class AppArchTextTests
{
    [Theory]
    [InlineData(AppArch.Unspecified, "Автоматически")]
    [InlineData(AppArch.X86, "32 (x86)")]
    [InlineData(AppArch.X86Preferred, "Приоритет 32 (x86)")]
    [InlineData(AppArch.X86_64, "64 (x86_64)")]
    [InlineData(AppArch.X86_64Preferred, "Приоритет 64 (x86_64)")]
    public void ToDisplay_matches_stock_1cestart_labels(AppArch arch, string expected)
        => Assert.Equal(expected, AppArchText.ToDisplay(arch));

    [Theory]
    [InlineData(AppArch.X86, "x86")]
    [InlineData(AppArch.X86Preferred, "x86_prt")]
    [InlineData(AppArch.X86_64, "x86_64")]
    [InlineData(AppArch.X86_64Preferred, "x86_64_prt")]
    [InlineData(AppArch.Unspecified, "")]
    public void ToV8i_unchanged_for_file_format(AppArch arch, string expected)
        => Assert.Equal(expected, AppArchText.ToV8i(arch));
}
