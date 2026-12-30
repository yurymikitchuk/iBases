using System.IO;
using System.Text.RegularExpressions;
using IBases.Models;

namespace IBases.Services;

public sealed record PlatformBin(
    string VersionFolder,
    string BinDirectory,
    string ThickExePath,
    string ThinExePath,
    bool Is64Bit);

/// <summary>Finds installed 1C platform bins (cfg → cache → scan).</summary>
public static class PlatformLocator
{
    private static readonly Regex VersionFolderRx = new(
        @"^\d+\.\d+(\.\d+)?(\.\d+)?$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    /// <summary>
    /// Stock-ish install roots plus real 64-bit Program Files for WoW64 (x86 process).
    /// <c>SpecialFolder.ProgramFiles</c> redirects to Program Files (x86) under WoW64;
    /// <c>ProgramW6432</c> is the native 64-bit Program Files path.
    /// </summary>
    public static IReadOnlyList<string> DefaultRoots { get; } = CreateDefaultRoots();

    /// <summary>
    /// Builds default scan roots. Optional args override env folders (tests).
    /// </summary>
    public static IReadOnlyList<string> CreateDefaultRoots(
        string? programFiles = null,
        string? programFilesX86 = null,
        string? programW6432 = null)
    {
        programFiles ??= Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        programFilesX86 ??= Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        programW6432 ??= Environment.GetEnvironmentVariable("ProgramW6432");

        var roots = new List<string>();
        void Add(string? baseDir, string leaf)
        {
            if (string.IsNullOrWhiteSpace(baseDir)) return;
            roots.Add(Path.Combine(baseDir, leaf));
        }

        Add(programFilesX86, "1cv8");
        Add(programFiles, "1cv8");
        Add(programFilesX86, "1cv82");
        Add(programFiles, "1cv82");
        // WoW64: x86 process must also scan native Program Files (copied/installed x64).
        Add(programW6432, "1cv8");
        Add(programW6432, "1cv82");

        return roots.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static PlatformBin? FindBest(
        string? versionFromIb,
        AppArch appArch,
        UiPrefs? prefs = null,
        StartCfg? cfg = null)
    {
        prefs ??= new UiPrefs();
        cfg ??= StartCfgReader.Load();

        var requested = (versionFromIb ?? "").Trim();
        var mapped = cfg.ResolveDefaultVersion(requested);
        var target = !string.IsNullOrEmpty(mapped) ? mapped! : requested;

        var arch = appArch;
        if (arch == AppArch.Unspecified)
            arch = cfg.ResolveArchFromDefaultVersion(
                !string.IsNullOrEmpty(mapped) ? requested : target);
        if (arch == AppArch.Unspecified)
            arch = AppArch.X86Preferred; // stock default when unset

        var roots = BuildRoots(cfg);

        // PRD fast path: cached exe that still exists → skip install scan.
        if (prefs.ClientBinCache is { Count: > 0 })
        {
            var cached = TryFromCache(prefs, target, arch);
            if (cached != null)
            {
                Remember(prefs, cached);
                return cached;
            }
        }

        // One filesystem/PE pass; exact → prefix → arch-fallback filter in memory.
        var installed = EnumerateInstalled(roots).ToList();

        // Exact mapped / full version first.
        if (!string.IsNullOrEmpty(target))
        {
            var exact = installed
                .Where(b => b.VersionFolder.Equals(target, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(b => ArchScore(b, arch))
                .ThenByDescending(b => b.Is64Bit ? 0 : 1) // stable tie-break
                .FirstOrDefault(b => ArchAllows(b, arch));

            if (exact != null)
            {
                Remember(prefs, exact);
                return exact;
            }
        }

        // Prefix search (Version=8.3 → highest 8.3.*), or empty → highest installed.
        var candidates = installed
            .Where(b => ArchAllows(b, arch))
            .Where(b => string.IsNullOrEmpty(target) || VersionMatches(b.VersionFolder, target))
            .ToList();

        if (candidates.Count == 0
            && arch is AppArch.X86 or AppArch.X86_64)
        {
            // Strict arch found nothing — do not silently fall back.
            return null;
        }

        if (candidates.Count == 0)
        {
            candidates = installed
                .Where(b => string.IsNullOrEmpty(target) || VersionMatches(b.VersionFolder, target))
                .ToList();
        }

        var best = candidates
            .OrderByDescending(b => ParseVersion(b.VersionFolder))
            .ThenByDescending(b => ArchScore(b, arch))
            .FirstOrDefault();

        if (best != null)
            Remember(prefs, best);

        return best;
    }

    public static IEnumerable<PlatformBin> EnumerateInstalled(IEnumerable<string>? roots = null)
    {
        var list = (roots ?? DefaultRoots).Distinct(StringComparer.OrdinalIgnoreCase);
        foreach (var root in list)
        {
            if (!Directory.Exists(root)) continue;

            foreach (var verDir in Directory.EnumerateDirectories(root))
            {
                var name = Path.GetFileName(verDir);
                if (!VersionFolderRx.IsMatch(name)) continue;
                var bin = TryCreateBin(name, Path.Combine(verDir, "bin"));
                if (bin != null) yield return bin;
            }

            var flat = TryCreateBin(Path.GetFileName(root) ?? "unknown", Path.Combine(root, "bin"));
            if (flat != null) yield return flat;
        }
    }

    public static IReadOnlyList<string> BuildRoots(StartCfg cfg)
    {
        var roots = new List<string>();
        roots.AddRange(cfg.InstalledLocations);
        roots.AddRange(DefaultRoots);
        return roots;
    }

    public static void Remember(UiPrefs prefs, PlatformBin bin)
    {
        prefs.ClientBinCache ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var bit = bin.Is64Bit ? "x64" : "x86";
        prefs.ClientBinCache[$"{bin.VersionFolder}|{bit}|thick"] = bin.ThickExePath;
        if (File.Exists(bin.ThinExePath))
            prefs.ClientBinCache[$"{bin.VersionFolder}|{bit}|thin"] = bin.ThinExePath;
    }

    public static bool VersionMatches(string installedFolder, string prefix)
    {
        if (string.IsNullOrWhiteSpace(prefix)) return true;
        return installedFolder.Equals(prefix, StringComparison.OrdinalIgnoreCase)
               || installedFolder.StartsWith(prefix + ".", StringComparison.OrdinalIgnoreCase);
    }

    public static bool Is64BitExecutable(string exePath)
    {
        try
        {
            using var fs = File.OpenRead(exePath);
            if (fs.Length < 0x40) return false;
            using var br = new BinaryReader(fs);
            if (br.ReadUInt16() != 0x5A4D) return false; // MZ
            fs.Position = 0x3C;
            var peOffset = br.ReadInt32();
            if (peOffset <= 0 || peOffset + 6 > fs.Length) return false;
            fs.Position = peOffset;
            if (br.ReadUInt32() != 0x00004550) return false; // PE\0\0
            var machine = br.ReadUInt16();
            return machine is 0x8664 or 0xAA64; // AMD64 / ARM64
        }
        catch
        {
            return exePath.Contains("Program Files", StringComparison.OrdinalIgnoreCase)
                   && !exePath.Contains("Program Files (x86)", StringComparison.OrdinalIgnoreCase);
        }
    }

    /// <summary>Parse AppArch from v8i field or /AppArch in AdditionalParameters (latter wins).</summary>
    public static AppArch ResolveAppArch(string? appArchField, string? additionalParameters)
    {
        var fromArgs = ParseAppArchFromAdditional(additionalParameters);
        if (fromArgs != AppArch.Unspecified)
            return fromArgs;
        return AppArchText.Parse(appArchField);
    }

    public static AppArch ParseAppArchFromAdditional(string? additional)
    {
        if (string.IsNullOrWhiteSpace(additional))
            return AppArch.Unspecified;

        var parts = additional.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            if (!parts[i].Equals("/AppArch", StringComparison.OrdinalIgnoreCase))
                continue;
            if (i + 1 < parts.Length)
                return AppArchText.Parse(parts[i + 1]);
        }
        return AppArch.Unspecified;
    }

    private static PlatformBin? TryFromCache(UiPrefs prefs, string target, AppArch arch)
    {
        if (prefs.ClientBinCache == null) return null;

        var matches = new List<PlatformBin>();
        foreach (var (key, path) in prefs.ClientBinCache)
        {
            var parts = key.Split('|');
            if (parts.Length < 3) continue;
            if (!File.Exists(path)) continue;

            var version = parts[0];
            if (!string.IsNullOrEmpty(target) && !VersionMatches(version, target))
                continue;

            var binDir = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(binDir)) continue;
            var bin = TryCreateBin(version, binDir);
            if (bin == null || !ArchAllows(bin, arch))
                continue;

            if (matches.All(m => !m.ThickExePath.Equals(bin.ThickExePath, StringComparison.OrdinalIgnoreCase)))
                matches.Add(bin);
        }

        if (matches.Count == 0)
            return null;

        // Exact version → highest ArchScore; else highest version, then ArchScore.
        // Do not early-return the first dictionary hit (x86 vs x64 order is unstable).
        var best = matches
            .OrderByDescending(b => !string.IsNullOrEmpty(target)
                                    && b.VersionFolder.Equals(target, StringComparison.OrdinalIgnoreCase)
                ? 1
                : 0)
            .ThenByDescending(b => ParseVersion(b.VersionFolder))
            .ThenByDescending(b => ArchScore(b, arch))
            .First();

        // Preferred: cache is a full answer only when preferred bitness is present.
        // Otherwise fall through to disk scan (stale x86-only cache must not hide x64).
        if (IsPreferredArch(arch) && !HasPreferredBitness(best, arch))
            return null;

        return best;
    }

    private static bool IsPreferredArch(AppArch arch) =>
        arch is AppArch.X86Preferred or AppArch.X86_64Preferred or AppArch.Unspecified;

    /// <summary>Whether <paramref name="bin"/> is the bitness preferred by prt/Auto.</summary>
    private static bool HasPreferredBitness(PlatformBin bin, AppArch arch) => arch switch
    {
        AppArch.X86_64Preferred => bin.Is64Bit,
        AppArch.X86Preferred or AppArch.Unspecified => !bin.Is64Bit,
        _ => true
    };

    private static bool ArchAllows(PlatformBin bin, AppArch arch) => arch switch
    {
        AppArch.X86 => !bin.Is64Bit,
        AppArch.X86_64 => bin.Is64Bit,
        _ => true // preferred / unspecified — both allowed, score decides
    };

    /// <summary>
    /// Stock prt rules: prefer matching bitness among equal versions;
    /// when versions differ, higher version wins first (caller sorts version desc).
    /// Score only breaks ties at same version.
    /// </summary>
    private static int ArchScore(PlatformBin bin, AppArch arch) => arch switch
    {
        AppArch.X86 => bin.Is64Bit ? 0 : 2,
        AppArch.X86_64 => bin.Is64Bit ? 2 : 0,
        AppArch.X86Preferred or AppArch.Unspecified => bin.Is64Bit ? 0 : 1,
        AppArch.X86_64Preferred => bin.Is64Bit ? 1 : 0,
        _ => 0
    };

    private static PlatformBin? TryCreateBin(string versionFolder, string binDir)
    {
        var thick = Path.Combine(binDir, "1cv8.exe");
        if (!File.Exists(thick)) return null;
        var thin = Path.Combine(binDir, "1cv8c.exe");
        return new PlatformBin(
            versionFolder,
            binDir,
            thick,
            File.Exists(thin) ? thin : thick,
            Is64BitExecutable(thick));
    }

    private static Version ParseVersion(string folder)
    {
        var parts = folder.Split('.');
        int N(int i) => i < parts.Length && int.TryParse(parts[i], out var n) ? n : 0;
        return new Version(N(0), N(1), N(2), N(3));
    }
}
