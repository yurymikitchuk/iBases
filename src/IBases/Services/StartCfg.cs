using System.IO;
using System.Text;
using IBases.Models;

namespace IBases.Services;

public sealed class DefaultVersionRule
{
    /// <summary>Requested prefix from IB Version= (e.g. 8.3).</summary>
    public string From { get; init; } = "";

    /// <summary>Concrete build to use (e.g. 8.3.26.1581).</summary>
    public string To { get; init; } = "";

    public AppArch Arch { get; init; } = AppArch.Unspecified;
}

/// <summary>Merged 1cestart.cfg (+ common cfg) settings relevant to launch.</summary>
public sealed class StartCfg
{
    public List<string> InstalledLocations { get; } = new();
    public List<DefaultVersionRule> DefaultVersions { get; } = new();
    public List<string> CommonInfoBases { get; } = new();
    public List<string> CommonCfgLocations { get; } = new();
    public List<string> ConfigurationTemplatesLocations { get; } = new();
    public AppArch DefaultArch { get; set; } = AppArch.Unspecified;

    /// <summary>UseHwLicenses from cfg; null = key absent (platform default).</summary>
    public bool? UseHwLicenses { get; set; }

    public static string UserCfgPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "1C", "1CEStart", "1cestart.cfg");

    public static string MachineCfgPath { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "1C", "1CEStart", "1cestart.cfg");

    /// <summary>
    /// Stock rule: when IB Version= equals DefaultVersion From (e.g. 8.3),
    /// use To (e.g. 8.3.26.1581). Longest From match wins.
    /// </summary>
    public string? ResolveDefaultVersion(string? requestedPrefix)
    {
        var prefix = (requestedPrefix ?? "").Trim();
        if (string.IsNullOrEmpty(prefix))
            return null;

        DefaultVersionRule? best = null;
        foreach (var rule in DefaultVersions)
        {
            if (string.IsNullOrEmpty(rule.From) || string.IsNullOrEmpty(rule.To))
                continue;

            // Exact From match only (Version=8.3 → From=8.3), not Version=8.3.26 → From=8.3.
            if (!prefix.Equals(rule.From, StringComparison.OrdinalIgnoreCase))
                continue;

            if (best == null || rule.From.Length > best.From.Length)
                best = rule;
        }

        return best?.To;
    }

    public AppArch ResolveArchFromDefaultVersion(string? requestedPrefix)
    {
        var prefix = (requestedPrefix ?? "").Trim();
        foreach (var rule in DefaultVersions.OrderByDescending(r => r.From.Length))
        {
            if (rule.Arch == AppArch.Unspecified) continue;
            if (string.IsNullOrEmpty(prefix))
                return rule.Arch;
            if (prefix.Equals(rule.From, StringComparison.OrdinalIgnoreCase)
                || prefix.Equals(rule.To, StringComparison.OrdinalIgnoreCase))
                return rule.Arch;
        }
        return DefaultArch;
    }
}

public static class StartCfgReader
{
    public static StartCfg Load()
    {
        var cfg = new StartCfg();
        MergeFile(cfg, StartCfg.MachineCfgPath);
        MergeFile(cfg, StartCfg.UserCfgPath);

        foreach (var common in cfg.CommonCfgLocations.ToList())
            MergeFile(cfg, common);

        return cfg;
    }

    public static StartCfg Parse(string text)
    {
        var cfg = new StartCfg();
        using var reader = new StringReader(text);
        while (reader.ReadLine() is { } line)
            ApplyLine(cfg, line);
        return cfg;
    }

    public static void MergeFile(StartCfg cfg, string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return;

        try
        {
            foreach (var line in ReadFileLines(path))
                ApplyLine(cfg, line);
        }
        catch
        {
            // Best-effort.
        }
    }

    public static IEnumerable<string> ReadFileLines(string path)
    {
        using var fs = File.OpenRead(path);
        Encoding encoding = Encoding.UTF8;
        if (fs.Length >= 2)
        {
            var b0 = fs.ReadByte();
            var b1 = fs.ReadByte();
            fs.Position = 0;
            if (b0 == 0xFF && b1 == 0xFE)
                encoding = Encoding.Unicode;
            else if (b0 == 0xFE && b1 == 0xFF)
                encoding = Encoding.BigEndianUnicode;
        }

        using var reader = new StreamReader(fs, encoding, detectEncodingFromByteOrderMarks: true);
        while (reader.ReadLine() is { } line)
            yield return line;
    }

    private static void ApplyLine(StartCfg cfg, string raw)
    {
        var line = raw.Trim();
        if (line.Length == 0 || line.StartsWith('#') || line.StartsWith(';'))
            return;

        var eq = line.IndexOf('=');
        if (eq <= 0) return;

        var key = line[..eq].Trim();
        var value = line[(eq + 1)..].Trim();
        if (value.Length == 0) return;

        if (key.Equals("InstalledLocation", StringComparison.OrdinalIgnoreCase))
        {
            if (!cfg.InstalledLocations.Contains(value, StringComparer.OrdinalIgnoreCase))
                cfg.InstalledLocations.Add(value);
            return;
        }

        if (key.Equals("CommonInfoBases", StringComparison.OrdinalIgnoreCase))
        {
            cfg.CommonInfoBases.Add(value);
            return;
        }

        if (key.Equals("CommonCfgLocation", StringComparison.OrdinalIgnoreCase))
        {
            if (!cfg.CommonCfgLocations.Contains(value, StringComparer.OrdinalIgnoreCase))
                cfg.CommonCfgLocations.Add(value);
            return;
        }

        if (key.Equals("DefaultVersion", StringComparison.OrdinalIgnoreCase))
        {
            if (TryParseDefaultVersion(value, out var rule))
                cfg.DefaultVersions.Add(rule);
            return;
        }

        if (key.Equals("AppArch", StringComparison.OrdinalIgnoreCase))
        {
            var arch = AppArchText.Parse(value);
            if (arch != AppArch.Unspecified)
                cfg.DefaultArch = arch;
            return;
        }

        if (key.Equals("ConfigurationTemplatesLocation", StringComparison.OrdinalIgnoreCase))
        {
            if (!cfg.ConfigurationTemplatesLocations.Contains(value, StringComparer.OrdinalIgnoreCase))
                cfg.ConfigurationTemplatesLocations.Add(value);
            return;
        }

        if (key.Equals("UseHwLicenses", StringComparison.OrdinalIgnoreCase))
        {
            if (value is "0" or "1")
                cfg.UseHwLicenses = value == "1";
        }
    }

    /// <summary>
    /// Formats: "8.3-8.3.4.150", "8.3.3.657", "8.3-8.3.4.150;x86_64", "8.3;x86_prt".
    /// </summary>
    public static bool TryParseDefaultVersion(string value, out DefaultVersionRule rule)
    {
        rule = new DefaultVersionRule();
        var arch = AppArch.Unspecified;
        var main = value;
        var semi = value.IndexOf(';');
        if (semi >= 0)
        {
            main = value[..semi].Trim();
            arch = AppArchText.Parse(value[(semi + 1)..].Trim());
        }

        if (string.IsNullOrWhiteSpace(main))
            return false;

        var dash = FindVersionRangeDash(main);
        if (dash > 0)
        {
            rule = new DefaultVersionRule
            {
                From = main[..dash].Trim(),
                To = main[(dash + 1)..].Trim(),
                Arch = arch
            };
            return rule.From.Length > 0 && rule.To.Length > 0;
        }

        var parts = main.Split('.');
        var from = parts.Length >= 2 ? $"{parts[0]}.{parts[1]}" : main;
        rule = new DefaultVersionRule
        {
            From = from,
            To = main,
            Arch = arch
        };
        return true;
    }

    /// <summary>Dash between two version numbers, not a path dash.</summary>
    private static int FindVersionRangeDash(string main)
    {
        for (var i = 1; i < main.Length - 1; i++)
        {
            if (main[i] != '-') continue;
            if (char.IsDigit(main[i - 1]) && char.IsDigit(main[i + 1]))
                return i;
        }
        return -1;
    }
}
