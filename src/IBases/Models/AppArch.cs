namespace IBases.Models;

/// <summary>v8i / 1cestart AppArch values (client bitness preference).</summary>
public enum AppArch
{
    /// <summary>Not set — stock default is x86_prt (prefer 32-bit).</summary>
    Unspecified,

    /// <summary>Only 32-bit.</summary>
    X86,

    /// <summary>Prefer 32-bit; allow newer 64-bit.</summary>
    X86Preferred,

    /// <summary>Only 64-bit.</summary>
    X86_64,

    /// <summary>Prefer 64-bit; allow newer 32-bit.</summary>
    X86_64Preferred
}

public static class AppArchText
{
    public static AppArch Parse(string? value) => (value ?? "").Trim().ToLowerInvariant() switch
    {
        "x86" => AppArch.X86,
        "x86_prt" => AppArch.X86Preferred,
        "x86_64" => AppArch.X86_64,
        "x86_64_prt" => AppArch.X86_64Preferred,
        _ => AppArch.Unspecified
    };

    public static string ToV8i(AppArch arch) => arch switch
    {
        AppArch.X86 => "x86",
        AppArch.X86Preferred => "x86_prt",
        AppArch.X86_64 => "x86_64",
        AppArch.X86_64Preferred => "x86_64_prt",
        _ => ""
    };

    /// <summary>Stock 1cestart combo labels for AppArch (UI only; v8i still uses ToV8i).</summary>
    public static string ToDisplay(AppArch arch) => arch switch
    {
        AppArch.X86 => "32 (x86)",
        AppArch.X86Preferred => "Приоритет 32 (x86)",
        AppArch.X86_64 => "64 (x86_64)",
        AppArch.X86_64Preferred => "Приоритет 64 (x86_64)",
        _ => "Автоматически"
    };
}
