namespace IBases.Services;

/// <summary>Parsed Connect= value from v8i.</summary>
public sealed class ConnectInfo
{
    public enum ConnectKind
    {
        File,
        Server,
        Web
    }

    public ConnectKind Kind { get; private init; }
    public string FilePath { get; private init; } = "";
    public string Server { get; private init; } = "";
    public string Ref { get; private init; } = "";
    public string WebUrl { get; private init; } = "";
    public string Raw { get; private init; } = "";

    public string ServerPath => string.IsNullOrEmpty(Ref) ? Server : $"{Server}\\{Ref}";

    public static bool TryParse(string? connect, out ConnectInfo info)
    {
        info = new ConnectInfo { Raw = (connect ?? "").Trim().TrimEnd(';') };
        if (string.IsNullOrWhiteSpace(info.Raw))
            return false;

        var file = GetQuotedValue(info.Raw, "File");
        if (!string.IsNullOrEmpty(file))
        {
            info = new ConnectInfo
            {
                Kind = ConnectKind.File,
                FilePath = file,
                Raw = info.Raw
            };
            return true;
        }

        var ws = GetQuotedValue(info.Raw, "ws")
                 ?? GetQuotedValue(info.Raw, "WS");
        if (!string.IsNullOrEmpty(ws))
        {
            info = new ConnectInfo
            {
                Kind = ConnectKind.Web,
                WebUrl = ws,
                Raw = info.Raw
            };
            return true;
        }

        var srvr = GetQuotedValue(info.Raw, "Srvr");
        var reference = GetQuotedValue(info.Raw, "Ref");
        if (!string.IsNullOrEmpty(srvr) && !string.IsNullOrEmpty(reference))
        {
            info = new ConnectInfo
            {
                Kind = ConnectKind.Server,
                Server = srvr,
                Ref = reference,
                Raw = info.Raw
            };
            return true;
        }

        return false;
    }

    public static string FormatFile(string path)
        => "File=\"" + Escape(path.Trim()) + "\";";

    public static string FormatServer(string server, string reference)
        => "Srvr=\"" + Escape(server.Trim()) + "\";Ref=\"" + Escape(reference.Trim()) + "\";";

    public static string FormatWeb(string url)
        => "ws=\"" + Escape(url.Trim()) + "\";";

    private static string Escape(string value)
        => (value ?? "").Replace("\"", "\"\"");

    /// <summary>Extracts Key="value" (supports escaped quotes as "").</summary>
    internal static string? GetQuotedValue(string source, string key)
    {
        var prefix = key + "=\"";
        var start = source.IndexOf(prefix, StringComparison.OrdinalIgnoreCase);
        if (start < 0) return null;
        start += prefix.Length;

        var sb = new System.Text.StringBuilder();
        for (var i = start; i < source.Length; i++)
        {
            var c = source[i];
            if (c == '"')
            {
                if (i + 1 < source.Length && source[i + 1] == '"')
                {
                    sb.Append('"');
                    i++;
                    continue;
                }
                return sb.ToString();
            }
            sb.Append(c);
        }
        return null;
    }
}
