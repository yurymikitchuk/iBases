using System.IO;
using System.Text;
using IBases.Models;

namespace IBases.Services;

/// <summary>
/// Writes user 1cestart.cfg (UTF-16 LE like stock) preserving unknown lines.
/// </summary>
public static class StartCfgWriter
{
    public static void SaveUserCfg(StartCfg cfg, string? path = null)
    {
        path ??= StartCfg.UserCfgPath;
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var existing = File.Exists(path)
            ? StartCfgReader.ReadFileLines(path).ToList()
            : new List<string>();

        // Only rewrite keys edited by Settings. Leave InstalledLocation / AppArch / opaque keys as-is.
        var managed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "CommonInfoBases",
            "ConfigurationTemplatesLocation",
            "DefaultVersion",
            "UseHwLicenses"
        };

        var kept = existing
            .Where(line =>
            {
                var t = line.Trim();
                if (t.Length == 0 || t.StartsWith('#') || t.StartsWith(';'))
                    return true;
                var eq = t.IndexOf('=');
                if (eq <= 0) return true;
                var key = t[..eq].Trim();
                return !managed.Contains(key);
            })
            .ToList();

        var sb = new StringBuilder();
        foreach (var line in kept)
            sb.Append(line).Append("\r\n");

        foreach (var common in cfg.CommonInfoBases)
        {
            if (string.IsNullOrWhiteSpace(common)) continue;
            sb.Append("CommonInfoBases=").Append(common.Trim()).Append("\r\n");
        }

        foreach (var tmpl in cfg.ConfigurationTemplatesLocations.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(tmpl)) continue;
            sb.Append("ConfigurationTemplatesLocation=").Append(tmpl.Trim()).Append("\r\n");
        }

        foreach (var rule in cfg.DefaultVersions)
        {
            if (string.IsNullOrWhiteSpace(rule.From) || string.IsNullOrWhiteSpace(rule.To))
                continue;
            sb.Append("DefaultVersion=").Append(rule.From).Append('-').Append(rule.To);
            if (rule.Arch != AppArch.Unspecified)
                sb.Append(';').Append(AppArchText.ToV8i(rule.Arch));
            sb.Append("\r\n");
        }

        if (cfg.UseHwLicenses is bool hw)
            sb.Append("UseHwLicenses=").Append(hw ? "1" : "0").Append("\r\n");

        File.WriteAllText(path, sb.ToString(), new UnicodeEncoding(bigEndian: false, byteOrderMark: true));
    }
}
