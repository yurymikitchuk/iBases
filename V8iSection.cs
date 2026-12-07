using IBases.Models;

namespace IBases.V8i;

/// <summary>One [...] section from a .v8i file. Unknown keys are kept for round-trip.</summary>
public sealed class V8iSection
{
    public required string Name { get; set; }

    /// <summary>Key/value pairs in file order.</summary>
    public List<KeyValuePair<string, string>> Entries { get; } = new();

    public string? Get(string key)
    {
        // First occurrence wins — matches stock behavior and survives duplicate keys.
        for (var i = 0; i < Entries.Count; i++)
        {
            if (string.Equals(Entries[i].Key, key, StringComparison.OrdinalIgnoreCase))
                return Entries[i].Value;
        }
        return null;
    }

    public void Set(string key, string value)
    {
        for (var i = 0; i < Entries.Count; i++)
        {
            if (string.Equals(Entries[i].Key, key, StringComparison.OrdinalIgnoreCase))
            {
                Entries[i] = new KeyValuePair<string, string>(Entries[i].Key, value);
                return;
            }
        }
        Entries.Add(new KeyValuePair<string, string>(key, value));
    }

    public void Remove(string key)
    {
        for (var i = Entries.Count - 1; i >= 0; i--)
        {
            if (string.Equals(Entries[i].Key, key, StringComparison.OrdinalIgnoreCase))
                Entries.RemoveAt(i);
        }
    }

    public void SetOrRemove(string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            Remove(key);
        else
            Set(key, value);
    }

    public bool HasConnect => !string.IsNullOrWhiteSpace(Get("Connect"));

    /// <summary>Groups have no Connect (OrderInList is typically -1).</summary>
    public bool IsGroup => !HasConnect;

    public bool IsExternal => Get("External") is "1" or "true" or "True";

    public string Id => Get("ID") ?? "";

    public string Connect => Get("Connect")?.Trim() ?? "";

    public string Folder => Get("Folder") ?? "/";

    public int OrderInList => int.TryParse(Get("OrderInList"), out var n) ? n : 0;

    public int OrderInTree => int.TryParse(Get("OrderInTree"), out var n) ? n : 0;

    public string Version => Get("Version")?.Trim() ?? "";

    public string AdditionalParameters => Get("AdditionalParameters")?.Trim() ?? "";

    public string AppArchField => Get("AppArch")?.Trim() ?? "";

    /// <summary>WA=1 → OS auth first; WA=0 → login/password; null if unset.</summary>
    public bool? UseWindowsAuth => ParseTriStateFlag(Get("WA"));

    /// <summary>WSA= for web-server OS auth.</summary>
    public bool? UseWebServerOsAuth => ParseTriStateFlag(Get("WSA"));

    public ClientAppMode AppMode => ParseApp(Get("App"));

    /// <summary>
    /// DefaultApp= remembered by stock when App=Auto + /AppAutoCheckMode.
    /// Only ThinClient / ThickClient; null if absent or unknown.
    /// </summary>
    public ClientAppMode? DefaultAppMode => ParseDefaultApp(Get("DefaultApp"));

    public ClientConnectionSpeed ConnectionSpeed => ParseConnectionSpeed(Get("ClientConnectionSpeed"));

    /// <summary>Stock DisableLocalSpeechToText= (null if key absent).</summary>
    public bool? DisableLocalSpeechToText => ParseTriStateFlag(Get("DisableLocalSpeechToText"));

    public static bool? ParseTriStateFlag(string? value) => (value ?? "").Trim() switch
    {
        "1" or "true" or "True" => true,
        "0" or "false" or "False" => false,
        _ => null
    };

    public static string FormatDisableLocalSpeechToText(bool disabled) => disabled ? "1" : "0";

    public static ClientAppMode ParseApp(string? value) => (value ?? "").Trim() switch
    {
        "ThinClient" => ClientAppMode.ThinClient,
        "ThickClient" => ClientAppMode.ThickClient,
        "WebClient" => ClientAppMode.WebClient,
        _ => ClientAppMode.Auto
    };

    /// <summary>Stock DefaultApp= is only ThinClient / ThickClient.</summary>
    public static ClientAppMode? ParseDefaultApp(string? value) => (value ?? "").Trim() switch
    {
        "ThinClient" => ClientAppMode.ThinClient,
        "ThickClient" => ClientAppMode.ThickClient,
        _ => null
    };

    public static string FormatApp(ClientAppMode mode) => mode switch
    {
        ClientAppMode.ThinClient => "ThinClient",
        ClientAppMode.ThickClient => "ThickClient",
        ClientAppMode.WebClient => "WebClient",
        _ => "Auto"
    };

    public static ClientConnectionSpeed ParseConnectionSpeed(string? value) => (value ?? "").Trim() switch
    {
        "Low" => ClientConnectionSpeed.Low,
        "Normal" => ClientConnectionSpeed.Normal,
        _ => ClientConnectionSpeed.Unspecified
    };

    public static string? FormatConnectionSpeed(ClientConnectionSpeed speed) => speed switch
    {
        ClientConnectionSpeed.Low => "Low",
        ClientConnectionSpeed.Normal => "Normal",
        _ => null
    };

    public static string NormalizeConnectValue(string connect)
    {
        var c = (connect ?? "").Trim();
        if (c.Length == 0) return "";
        return c.EndsWith(';') ? c : c + ";";
    }

    /// <summary>UI title = [.v8i] section name as-is (Connect is a separate key).</summary>
    public string DisplayName => Name;

    /// <summary>Full folder path for this group: Folder + Name.</summary>
    public string GroupPath
    {
        get
        {
            var folder = Folder.TrimEnd('/');
            if (string.IsNullOrEmpty(folder)) folder = "";
            return folder + "/" + Name;
        }
    }
}
