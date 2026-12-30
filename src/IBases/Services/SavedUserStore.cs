using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace IBases.Services;

/// <summary>
/// Last username from %APPDATA%\1C\1cv8\&lt;ID&gt;\ (lognhist.reg / def.usr).
/// Launch does not pass this name as /N — stock 1cestart leaves login to the client.
/// </summary>
public static class SavedUserStore
{
    private static readonly Regex DefUsrRx = new(
        @"^\{\s*""((?:\\.|[^""])*)""\s*\}$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex QuotedRx = new(
        @"""((?:\\.|[^""])*)""",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly string[] ProfileRoots =
    [
        "1cv8",
        "1Cv82",
        "1Cv81"
    ];

    public static string? TryGetLastUser(string? infoBaseId)
    {
        if (string.IsNullOrWhiteSpace(infoBaseId))
            return null;

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        foreach (var root in ProfileRoots)
        {
            var dir = Path.Combine(appData, "1C", root, infoBaseId.Trim());
            if (!Directory.Exists(dir))
                continue;

            var hist = Path.Combine(dir, "lognhist.reg");
            if (TryReadLognhist(hist, out var fromHist))
                return fromHist;

            var def = Path.Combine(dir, "def.usr");
            if (TryReadDefUsr(def, out var fromDef))
                return fromDef;
        }

        return null;
    }

    public static bool TryReadDefUsr(string path, out string userName)
    {
        userName = "";
        try
        {
            if (!File.Exists(path))
                return false;

            var text = File.ReadAllText(path, Encoding.UTF8).Trim().TrimStart('\uFEFF');
            var m = DefUsrRx.Match(text);
            if (!m.Success)
                return false;

            userName = Unescape(m.Groups[1].Value).Trim();
            return userName.Length > 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool TryReadLognhist(string path, out string userName)
    {
        userName = "";
        try
        {
            if (!File.Exists(path))
                return false;

            var text = File.ReadAllText(path, Encoding.UTF8).Trim().TrimStart('\uFEFF');
            foreach (Match m in QuotedRx.Matches(text))
            {
                var value = Unescape(m.Groups[1].Value).Trim();
                if (value.Length == 0)
                    continue;
                userName = value;
                return true;
            }

            return false;
        }
        catch
        {
            return false;
        }
    }

    private static string Unescape(string s)
        => s.Replace("\\\"", "\"", StringComparison.Ordinal)
            .Replace("\\\\", "\\", StringComparison.Ordinal);
}
