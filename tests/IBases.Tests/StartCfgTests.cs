using IBases.Models;
using IBases.Services;
using Xunit;

namespace IBases.Tests;

public class StartCfgTests
{
    [Fact]
    public void Parse_InstalledLocation_and_DefaultVersion_mapping()
    {
        var cfg = StartCfgReader.Parse("""
            InstalledLocation=D:\1C\1cv8
            DefaultVersion=8.3-8.3.26.1581
            DefaultVersion=8.3.10-8.3.10.2667
            DefaultVersion=8.5-8.5.1.100;x86_64_prt
            AppArch=x86_prt
            """);

        Assert.Contains(@"D:\1C\1cv8", cfg.InstalledLocations);
        Assert.Equal(AppArch.X86Preferred, cfg.DefaultArch);
        Assert.Equal("8.3.26.1581", cfg.ResolveDefaultVersion("8.3"));
        Assert.Equal("8.3.10.2667", cfg.ResolveDefaultVersion("8.3.10"));
        Assert.Null(cfg.ResolveDefaultVersion("8.3.26")); // exact build — no From match
        Assert.Equal("8.5.1.100", cfg.ResolveDefaultVersion("8.5"));
        Assert.Equal(AppArch.X86_64Preferred, cfg.ResolveArchFromDefaultVersion("8.5"));
    }

    [Fact]
    public void TryParseDefaultVersion_single_and_with_arch()
    {
        Assert.True(StartCfgReader.TryParseDefaultVersion("8.3.3.657", out var single));
        Assert.Equal("8.3", single.From);
        Assert.Equal("8.3.3.657", single.To);

        Assert.True(StartCfgReader.TryParseDefaultVersion("8.3;x86_64", out var archOnly));
        Assert.Equal("8.3", archOnly.From);
        Assert.Equal("8.3", archOnly.To);
        Assert.Equal(AppArch.X86_64, archOnly.Arch);
    }

    [Fact]
    public void ResolveAppArch_additional_parameters_override_field()
    {
        var arch = PlatformLocator.ResolveAppArch("x86", "/AppArch x86_64_prt /Debug");
        Assert.Equal(AppArch.X86_64Preferred, arch);
    }

    [Fact]
    public void FindBest_uses_DefaultVersion_and_InstalledLocation()
    {
        // Use real machine installs + a cfg mapping 8.3 → highest known if present.
        var installed = PlatformLocator.EnumerateInstalled(PlatformLocator.DefaultRoots).ToList();
        if (installed.Count == 0)
            return; // nothing to assert on this machine

        var newest83 = installed
            .Where(b => PlatformLocator.VersionMatches(b.VersionFolder, "8.3"))
            .OrderByDescending(b => b.VersionFolder)
            .FirstOrDefault();

        var cfg = new StartCfg();
        foreach (var root in PlatformLocator.DefaultRoots)
            cfg.InstalledLocations.Add(root);

        if (newest83 != null)
        {
            cfg.DefaultVersions.Add(new DefaultVersionRule
            {
                From = "8.3",
                To = newest83.VersionFolder
            });
        }

        var prefs = new UiPrefs();
        var bin = PlatformLocator.FindBest("8.3", AppArch.X86Preferred, prefs, cfg);
        Assert.NotNull(bin);
        if (newest83 != null)
            Assert.Equal(newest83.VersionFolder, bin!.VersionFolder);
    }

    [Fact]
    public void FindBest_empty_version_picks_highest_installed()
    {
        var installed = PlatformLocator.EnumerateInstalled(PlatformLocator.DefaultRoots).ToList();
        if (installed.Count == 0)
            return;

        var prefs = new UiPrefs();
        var cfg = new StartCfg();
        foreach (var root in PlatformLocator.DefaultRoots)
            cfg.InstalledLocations.Add(root);

        var bin = PlatformLocator.FindBest("", AppArch.X86Preferred, prefs, cfg);
        Assert.NotNull(bin);

        var max = installed.Max(b =>
        {
            var p = b.VersionFolder.Split('.');
            int N(int i) => i < p.Length && int.TryParse(p[i], out var n) ? n : 0;
            return new Version(N(0), N(1), N(2), N(3));
        });
        var got = bin!.VersionFolder.Split('.');
        int G(int i) => i < got.Length && int.TryParse(got[i], out var n) ? n : 0;
        Assert.Equal(max, new Version(G(0), G(1), G(2), G(3)));
    }

    [Fact]
    public void FindBest_uses_client_bin_cache_before_scan()
    {
        var root = Path.Combine(Path.GetTempPath(), "ibases-cache-" + Guid.NewGuid().ToString("N"));
        var version = "8.3.99.9999";
        var binDir = Path.Combine(root, version, "bin");
        Directory.CreateDirectory(binDir);
        var thick = Path.Combine(binDir, "1cv8.exe");
        // Minimal MZ so Is64BitExecutable does not throw; treated as x86.
        File.WriteAllBytes(thick, [0x4D, 0x5A, ..new byte[62]]);
        try
        {
            var prefs = new UiPrefs
            {
                ClientBinCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    [$"{version}|x86|thick"] = thick
                }
            };
            var cfg = new StartCfg(); // empty roots → scan would find nothing useful for 8.3.99.9999

            var bin = PlatformLocator.FindBest(version, AppArch.X86Preferred, prefs, cfg);
            Assert.NotNull(bin);
            Assert.Equal(version, bin!.VersionFolder);
            Assert.Equal(thick, bin.ThickExePath);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { /* best-effort */ }
        }
    }

    [Fact]
    public void FindBest_skips_stale_cache_and_scans()
    {
        var installed = PlatformLocator.EnumerateInstalled(PlatformLocator.DefaultRoots).ToList();
        if (installed.Count == 0)
            return;

        var prefs = new UiPrefs
        {
            ClientBinCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["8.3.1.1|x86|thick"] = Path.Combine(Path.GetTempPath(), "missing-1cv8-" + Guid.NewGuid().ToString("N") + ".exe")
            }
        };
        var cfg = new StartCfg();
        foreach (var root in PlatformLocator.DefaultRoots)
            cfg.InstalledLocations.Add(root);

        var bin = PlatformLocator.FindBest(installed[0].VersionFolder, AppArch.X86Preferred, prefs, cfg);
        Assert.NotNull(bin);
        Assert.Equal(installed[0].VersionFolder, bin!.VersionFolder);
    }
}
