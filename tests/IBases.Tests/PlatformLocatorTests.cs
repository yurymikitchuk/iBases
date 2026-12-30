using IBases.Models;
using IBases.Services;
using Xunit;

namespace IBases.Tests;

public class PlatformLocatorTests
{
    [Fact]
    public void FindBest_strict_x64_sees_ProgramW6432_install()
    {
        Assert.False(Environment.Is64BitProcess, "Test host must be x86 (WoW64) to validate ProgramW6432.");

        var pf64 = Environment.GetEnvironmentVariable("ProgramW6432");
        if (string.IsNullOrWhiteSpace(pf64))
            return;

        var x64Root = Path.Combine(pf64, "1cv8");
        var x64Bins = PlatformLocator.EnumerateInstalled([x64Root])
            .Where(b => b.Is64Bit)
            .ToList();
        if (x64Bins.Count == 0)
            return; // no native Program Files x64 platform on this machine

        // Mimic ui.json with only x86 cache entries — must not block x64 scan.
        var prefs = new UiPrefs
        {
            ClientBinCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["8.3.26.1581|x86|thick"] = @"C:\Program Files (x86)\1cv8\8.3.26.1581\bin\1cv8.exe"
            }
        };
        var cfg = new StartCfg();
        var best = PlatformLocator.FindBest("8.3", AppArch.X86_64, prefs, cfg);
        Assert.NotNull(best);
        Assert.True(best!.Is64Bit);
        Assert.StartsWith(pf64, best.ThickExePath, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void FindBest_prt64_x86_only_cache_rescans_and_picks_x64()
    {
        using var tmp = new TempPlatformTree();
        tmp.AddBin("9.9.9.1", is64Bit: false);
        tmp.AddBin("9.9.9.1", is64Bit: true);

        var prefs = new UiPrefs
        {
            ClientBinCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["9.9.9.1|x86|thick"] = tmp.ExePath("9.9.9.1", is64Bit: false)
            }
        };
        var cfg = new StartCfg();
        cfg.InstalledLocations.Add(tmp.RootX86);
        cfg.InstalledLocations.Add(tmp.RootX64);

        var best = PlatformLocator.FindBest("9.9.9.1", AppArch.X86_64Preferred, prefs, cfg);
        Assert.NotNull(best);
        Assert.True(best!.Is64Bit);
        Assert.Equal(tmp.ExePath("9.9.9.1", is64Bit: true), best.ThickExePath);
    }

    [Fact]
    public void FindBest_prt64_x64_cache_hit_skips_need_for_scan_choice()
    {
        using var tmp = new TempPlatformTree();
        tmp.AddBin("9.9.9.2", is64Bit: false);
        tmp.AddBin("9.9.9.2", is64Bit: true);

        var x64Exe = tmp.ExePath("9.9.9.2", is64Bit: true);
        var prefs = new UiPrefs
        {
            ClientBinCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["9.9.9.2|x64|thick"] = x64Exe,
                ["9.9.9.2|x86|thick"] = tmp.ExePath("9.9.9.2", is64Bit: false)
            }
        };
        var cfg = new StartCfg();
        cfg.InstalledLocations.Add(tmp.RootX86);
        cfg.InstalledLocations.Add(tmp.RootX64);

        var best = PlatformLocator.FindBest("9.9.9.2", AppArch.X86_64Preferred, prefs, cfg);
        Assert.NotNull(best);
        Assert.True(best!.Is64Bit);
        Assert.Equal(x64Exe, best.ThickExePath);
    }

    [Fact]
    public void FindBest_prt64_x86_only_on_disk_falls_back_to_x86()
    {
        using var tmp = new TempPlatformTree();
        tmp.AddBin("9.9.9.3", is64Bit: false);

        var prefs = new UiPrefs
        {
            ClientBinCache = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["9.9.9.3|x86|thick"] = tmp.ExePath("9.9.9.3", is64Bit: false)
            }
        };
        var cfg = new StartCfg();
        cfg.InstalledLocations.Add(tmp.RootX86);

        var best = PlatformLocator.FindBest("9.9.9.3", AppArch.X86_64Preferred, prefs, cfg);
        Assert.NotNull(best);
        Assert.False(best!.Is64Bit);
    }

    [Fact]
    public void CreateDefaultRoots_includes_ProgramW6432_when_set()
    {
        var roots = PlatformLocator.CreateDefaultRoots(
            programFiles: @"C:\Program Files (x86)",
            programFilesX86: @"C:\Program Files (x86)",
            programW6432: @"C:\Program Files");

        Assert.Contains(@"C:\Program Files\1cv8", roots, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(@"C:\Program Files\1cv82", roots, StringComparer.OrdinalIgnoreCase);
        Assert.Contains(@"C:\Program Files (x86)\1cv8", roots, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void CreateDefaultRoots_skips_empty_ProgramW6432()
    {
        // Empty string = caller opted out (null would fall back to process env).
        var roots = PlatformLocator.CreateDefaultRoots(
            programFiles: @"C:\Program Files (x86)",
            programFilesX86: @"C:\Program Files (x86)",
            programW6432: "");

        Assert.DoesNotContain(
            roots,
            r => r.Equals(@"C:\Program Files\1cv8", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2, roots.Count); // 1cv8 + 1cv82 under (x86) only after Distinct
    }

    [Fact]
    public void CreateDefaultRoots_dedupes_when_ProgramFiles_equals_ProgramW6432()
    {
        // Native x64 process: ProgramFiles == ProgramW6432.
        var roots = PlatformLocator.CreateDefaultRoots(
            programFiles: @"C:\Program Files",
            programFilesX86: @"C:\Program Files (x86)",
            programW6432: @"C:\Program Files");

        Assert.Equal(1, roots.Count(r => r.Equals(@"C:\Program Files\1cv8", StringComparison.OrdinalIgnoreCase)));
        Assert.Contains(@"C:\Program Files (x86)\1cv8", roots, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Temp &lt;root&gt;\version\bin\1cv8.exe trees with minimal PE headers.</summary>
    private sealed class TempPlatformTree : IDisposable
    {
        private readonly string _root = Path.Combine(
            Path.GetTempPath(),
            "ibases-plat-" + Guid.NewGuid().ToString("N"));

        public string RootX86 => Path.Combine(_root, "x86");
        public string RootX64 => Path.Combine(_root, "x64");

        public void AddBin(string version, bool is64Bit)
        {
            var root = is64Bit ? RootX64 : RootX86;
            var bin = Path.Combine(root, version, "bin");
            Directory.CreateDirectory(bin);
            WriteMinimalPe(Path.Combine(bin, "1cv8.exe"), is64Bit ? (ushort)0x8664 : (ushort)0x14C);
        }

        public string ExePath(string version, bool is64Bit) =>
            Path.Combine(is64Bit ? RootX64 : RootX86, version, "bin", "1cv8.exe");

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(_root))
                    Directory.Delete(_root, recursive: true);
            }
            catch
            {
                // best-effort cleanup
            }
        }

        private static void WriteMinimalPe(string path, ushort machine)
        {
            const int peOffset = 0x80;
            var bytes = new byte[peOffset + 8];
            bytes[0] = 0x4D; // M
            bytes[1] = 0x5A; // Z
            BitConverter.GetBytes(peOffset).CopyTo(bytes, 0x3C);
            BitConverter.GetBytes(0x00004550).CopyTo(bytes, peOffset); // PE\0\0
            BitConverter.GetBytes(machine).CopyTo(bytes, peOffset + 4);
            File.WriteAllBytes(path, bytes);
        }
    }
}
