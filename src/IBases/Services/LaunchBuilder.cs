using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using IBases.Models;

namespace IBases.Services;

public enum LaunchTarget
{
    Enterprise,
    Designer
}

public sealed class LaunchPlan
{
    public required LaunchTarget Target { get; init; }
    public bool IsWebBrowser { get; init; }
    public string? Url { get; init; }
    public string? ExecutablePath { get; init; }
    public string Arguments { get; init; } = "";
    public string? Error { get; init; }
    public PlatformBin? Platform { get; init; }

    public bool Ok => Error == null;

    /// <summary>
    /// When true, an immediate exit of the started PID is not treated as failure
    /// (platform often hands off to another 1cv8/1cv8c under /AppAutoCheckMode). B8.
    /// </summary>
    public bool TolerateImmediateExit { get; init; }

    /// <summary>
    /// Starts the client. Waits until its UI message loop is ready (or timeout) —
    /// that is only "window appeared", not "infobase connected".
    /// Returns false if the process exited immediately (keep launcher open to fix settings),
    /// unless <see cref="TolerateImmediateExit"/> is set.
    /// WaitForInputIdle runs on a worker thread so the launcher UI can stay responsive.
    /// </summary>
    public Task<bool> StartAsync(int inputIdleTimeoutMs = 20_000)
    {
        if (!Ok) throw new InvalidOperationException(Error);

        if (IsWebBrowser)
        {
            if (string.IsNullOrWhiteSpace(Url))
                throw new InvalidOperationException("Не задан URL веб-клиента.");
            Process.Start(new ProcessStartInfo
            {
                FileName = Url,
                UseShellExecute = true
            });
            return Task.FromResult(true);
        }

        if (string.IsNullOrWhiteSpace(ExecutablePath) || !File.Exists(ExecutablePath))
            throw new FileNotFoundException("Не найден исполняемый файл клиента 1С.", ExecutablePath);

        var process = Process.Start(new ProcessStartInfo
        {
            FileName = ExecutablePath,
            Arguments = Arguments,
            UseShellExecute = false,
            WorkingDirectory = Path.GetDirectoryName(ExecutablePath) ?? ""
        });

        if (process == null)
            return Task.FromResult(false);

        if (inputIdleTimeoutMs <= 0)
            return Task.FromResult(EvaluateHandoff(process, TolerateImmediateExit));

        return Task.Run(() =>
        {
            try
            {
                process.WaitForInputIdle(inputIdleTimeoutMs);
            }
            catch (InvalidOperationException)
            {
                // No GUI message loop, or process already exited.
            }

            return EvaluateHandoff(process, TolerateImmediateExit);
        });
    }

    /// <summary>
    /// After WaitForInputIdle: live process = OK; exited = OK only if tolerate
    /// (1C auto-check handoff). Exposed for tests. B8.
    /// </summary>
    internal static bool EvaluateHandoff(Process process, bool tolerateImmediateExit)
    {
        if (IsProcessAlive(process))
            return true;
        return tolerateImmediateExit;
    }

    private static bool IsProcessAlive(Process process)
    {
        // Fast-fail (bad exe args, immediate crash): keep launcher open.
        // Connection errors usually leave 1C running with a dialog — then we close like stock.
        try
        {
            process.Refresh();
            return !process.HasExited;
        }
        catch
        {
            return false;
        }
    }
}

public static class LaunchBuilder
{
    public static LaunchPlan BuildEnterprise(
        BaseNode node,
        ClientAppMode requestedMode,
        UiPrefs prefs,
        StartCfg? cfg = null,
        string? oneShotAdditional = null)
    {
        if (node.IsGroup)
            return Fail(LaunchTarget.Enterprise, "Выберите информационную базу.");

        if (!ConnectInfo.TryParse(node.ConnectString, out var connect))
            return Fail(LaunchTarget.Enterprise, "Не удалось разобрать строку соединения (Connect).");

        var mode = ResolveMode(requestedMode, node.AppMode, node.DefaultAppMode);
        var autoCheckMode = UseAppAutoCheckMode(requestedMode, node.AppMode);
        var oneShot = (oneShotAdditional ?? "").Trim();

        if (mode == ClientAppMode.WebClient)
        {
            if (oneShot.Length > 0)
                return Fail(LaunchTarget.Enterprise,
                    "Для веб-клиента параметры командной строки не используются.");

            if (connect.Kind != ConnectInfo.ConnectKind.Web || string.IsNullOrWhiteSpace(connect.WebUrl))
                return Fail(LaunchTarget.Enterprise, "Для веб-клиента в Connect нужен параметр ws=\"…\".");

            return new LaunchPlan
            {
                Target = LaunchTarget.Enterprise,
                IsWebBrowser = true,
                Url = connect.WebUrl
            };
        }

        cfg ??= StartCfgReader.Load();
        var useThin = mode == ClientAppMode.ThinClient;
        // Merge one-shot before arch resolve so /AppArch in «Запуск с параметрами» picks the exe. B7.
        var additional = MergeAdditionalParameters(
            ResolveAdditionalParameters(node),
            oneShot);
        var arch = PlatformLocator.ResolveAppArch(node.AppArchField, additional);
        var platform = PlatformLocator.FindBest(node.Version, arch, prefs, cfg);
        if (platform == null)
            return Fail(LaunchTarget.Enterprise, "Не найдена установленная платформа 1С (1cv8).");

        var exe = useThin ? platform.ThinExePath : platform.ThickExePath;
        if (!File.Exists(exe))
            return Fail(LaunchTarget.Enterprise, $"Не найден файл клиента:\n{exe}");

        // Speed comes only from the IB's ClientConnectionSpeed= (no window-level override).
        var effectiveLow = ResolveLowSpeed(node.ConnectionSpeed) && useThin;
        var args = BuildArgs(
            "ENTERPRISE",
            connect,
            effectiveLow,
            additional,
            node.UseWindowsAuth,
            node.UseWebServerOsAuth,
            SavedUserStore.TryGetLastUser(node.Id),
            node.ListName);
        // Stock: App=Auto → start DefaultApp (or thin) and let the client pick/restart via /AppAutoCheckMode.
        if (autoCheckMode && !ContainsSwitch(args, "/AppAutoCheckMode"))
            args += " /AppAutoCheckMode";
        args = AppendCommonClientSwitches(args, additional, node.Version, cfg);
        return new LaunchPlan
        {
            Target = LaunchTarget.Enterprise,
            ExecutablePath = exe,
            Arguments = args,
            Platform = platform,
            // First PID often exits when the platform restarts under auto-check. B8.
            TolerateImmediateExit = autoCheckMode
                || ContainsSwitch(args, "/AppAutoCheckMode")
                || ContainsSwitch(args, "/AppAutoCheckVersion+")
        };
    }

    public static LaunchPlan BuildDesigner(
        BaseNode node,
        UiPrefs prefs,
        StartCfg? cfg = null)
    {
        if (node.IsGroup)
            return Fail(LaunchTarget.Designer, "Выберите информационную базу.");

        if (!ConnectInfo.TryParse(node.ConnectString, out var connect))
            return Fail(LaunchTarget.Designer, "Не удалось разобрать строку соединения (Connect).");

        if (connect.Kind == ConnectInfo.ConnectKind.Web)
            return Fail(LaunchTarget.Designer, "Конфигуратор не запускается для веб-публикации (ws=).");

        cfg ??= StartCfgReader.Load();
        var arch = PlatformLocator.ResolveAppArch(node.AppArchField, node.AdditionalParameters);
        var platform = PlatformLocator.FindBest(node.Version, arch, prefs, cfg);
        if (platform == null)
            return Fail(LaunchTarget.Designer, "Не найдена установленная платформа 1С (1cv8).");

        if (!File.Exists(platform.ThickExePath))
            return Fail(LaunchTarget.Designer, $"Не найден 1cv8.exe:\n{platform.ThickExePath}");

        var additional = ResolveAdditionalParameters(node);
        var args = BuildArgs(
            "DESIGNER",
            connect,
            lowSpeed: false,
            additional,
            node.UseWindowsAuth,
            node.UseWebServerOsAuth,
            SavedUserStore.TryGetLastUser(node.Id),
            node.ListName);
        args = AppendCommonClientSwitches(args, additional, node.Version, cfg);
        return new LaunchPlan
        {
            Target = LaunchTarget.Designer,
            ExecutablePath = platform.ThickExePath,
            Arguments = args,
            Platform = platform
        };
    }

    /// <summary>
    /// Stock «Перейти по ссылке»: ENTERPRISE /url"…".
    /// Absolute e1c:/http(s) links carry the infobase address; /F /S /WS are not used.
    /// http(s) → thin client only; e1c → thin (platform also accepts thick).
    /// </summary>
    public static LaunchPlan BuildUrlNavigate(string url, UiPrefs prefs, StartCfg? cfg = null)
    {
        if (!NavigationLink.TryNormalize(url, out var link, out var error))
            return Fail(LaunchTarget.Enterprise, error ?? "Укажите ссылку.");

        var platform = PlatformLocator.FindBest("", AppArch.Unspecified, prefs, cfg);
        if (platform == null)
            return Fail(LaunchTarget.Enterprise, "Не найдена установленная платформа 1С.");

        // http(s) require thin; e1c works with both — prefer thin like stock Auto.
        var exe = platform.ThinExePath;
        if (string.IsNullOrWhiteSpace(exe) || !File.Exists(exe))
            exe = platform.ThickExePath;

        if (NavigationLink.IsHttp(link) && !File.Exists(platform.ThinExePath))
            return Fail(LaunchTarget.Enterprise, "Для ссылок http(s) нужен тонкий клиент (1cv8c.exe).");

        return new LaunchPlan
        {
            Target = LaunchTarget.Enterprise,
            ExecutablePath = exe,
            Arguments = "ENTERPRISE /url" + Quote(link),
            Platform = platform
        };
    }

    /// <summary>
    /// Menu override → App= → when both Auto, DefaultApp= (Thin/Thick) → else Thin (stock).
    /// </summary>
    public static ClientAppMode ResolveMode(
        ClientAppMode requested,
        ClientAppMode fromV8i,
        ClientAppMode? defaultApp = null)
    {
        if (requested != ClientAppMode.Auto)
            return requested;
        if (fromV8i != ClientAppMode.Auto)
            return fromV8i;
        if (defaultApp is ClientAppMode.ThinClient or ClientAppMode.ThickClient)
            return defaultApp.Value;
        return ClientAppMode.ThinClient;
    }

    /// <summary>Stock passes /AppAutoCheckMode only when App=Auto and launch request is Auto.</summary>
    public static bool UseAppAutoCheckMode(ClientAppMode requested, ClientAppMode fromV8i)
        => requested == ClientAppMode.Auto && fromV8i == ClientAppMode.Auto;

    /// <summary>
    /// Full platform build like 8.3.26.1581 — four numeric parts.
    /// Prefixes (8.3 / 8.3.26) are not full.
    /// </summary>
    public static bool IsFullPlatformVersion(string? version)
    {
        var v = (version ?? "").Trim();
        if (v.Length == 0) return false;
        var parts = v.Split('.');
        if (parts.Length != 4) return false;
        foreach (var p in parts)
        {
            if (p.Length == 0 || !int.TryParse(p, out _))
                return false;
        }
        return true;
    }

    /// <summary>
    /// Enable stock version auto-pick when Version= is empty/prefix and DefaultVersion
    /// does not pin a full build (server may still require another release).
    /// </summary>
    public static bool UseAppAutoCheckVersion(string? versionFromIb, StartCfg? cfg = null)
    {
        var requested = (versionFromIb ?? "").Trim();
        if (IsFullPlatformVersion(requested))
            return false;

        var mapped = cfg?.ResolveDefaultVersion(requested);
        if (IsFullPlatformVersion(mapped))
            return false;

        return true;
    }

    /// <summary>
    /// cfg UseHwLicenses=1 → +; =0 or absent → - (PRD fast path / no HASP hunt).
    /// </summary>
    public static string ResolveUseHwLicensesSwitch(bool? useHwLicenses)
        => useHwLicenses == true ? "/UseHwLicenses+" : "/UseHwLicenses-";

    public static bool ResolveLowSpeed(ClientConnectionSpeed fromV8i)
        => fromV8i == ClientConnectionSpeed.Low;

    /// <summary>
    /// Appends /UseHwLicenses± and /AppAutoCheckVersion± unless already present
    /// in the final args (e.g. from AdditionalParameters).
    /// </summary>
    public static string AppendCommonClientSwitches(
        string args,
        string? additionalParameters,
        string? versionFromIb,
        StartCfg? cfg)
    {
        var result = args ?? "";
        var additional = additionalParameters ?? "";

        if (!ContainsSwitch(result, "/UseHwLicenses") && !ContainsSwitch(additional, "/UseHwLicenses"))
            result += " " + ResolveUseHwLicensesSwitch(cfg?.UseHwLicenses);

        if (!ContainsSwitch(result, "/AppAutoCheckVersion") && !ContainsSwitch(additional, "/AppAutoCheckVersion"))
        {
            result += UseAppAutoCheckVersion(versionFromIb, cfg)
                ? " /AppAutoCheckVersion+"
                : " /AppAutoCheckVersion-";
        }

        return result;
    }

    public static string BuildArgs(
        string mode,
        ConnectInfo connect,
        bool lowSpeed,
        string? additionalParameters,
        bool? useWindowsAuth = null,
        bool? useWebServerOsAuth = null,
        string? userName = null,
        string? listName = null)
    {
        var sb = new StringBuilder();
        sb.Append(mode);

        if (!string.IsNullOrWhiteSpace(listName))
        {
            sb.Append(" /IBName").Append(Quote(listName));
        }
        else
        {
            switch (connect.Kind)
            {
                case ConnectInfo.ConnectKind.File:
                    sb.Append(" /F").Append(Quote(connect.FilePath));
                    break;
                case ConnectInfo.ConnectKind.Server:
                    sb.Append(" /S").Append(Quote(connect.ServerPath));
                    break;
                case ConnectInfo.ConnectKind.Web:
                    sb.Append(" /WS").Append(Quote(connect.WebUrl));
                    break;
            }
        }

        var additional = additionalParameters?.Trim() ?? "";
        var additionalHasN = ContainsSwitch(additional, "/N");
        var additionalHasWa = ContainsSwitch(additional, "/WA");
        var additionalHasWsa = ContainsSwitch(additional, "/WSA");

        if (!additionalHasN && !string.IsNullOrWhiteSpace(userName))
            sb.Append(" /N").Append(Quote(userName));

        if (!additionalHasWa && useWindowsAuth == false)
            sb.Append(" /WA-");

        if (!additionalHasWsa && useWebServerOsAuth == false)
            sb.Append(" /WSA-");
        else if (!additionalHasWsa && useWebServerOsAuth == true)
            sb.Append(" /WSA+");

        // One /O only: Additional / one-shot win over card ClientConnectionSpeed=Low. B6.
        if (lowSpeed && !ContainsSwitch(additional, "/O"))
            sb.Append(" /O Low");

        if (additional.Length > 0)
            sb.Append(' ').Append(additional);

        return sb.ToString();
    }

    private const string DisableLocalSpeechSwitch = "/DisableLocalSpeech";

    /// <summary>
    /// Switches that a one-shot launch line may override in the base AdditionalParameters.
    /// </summary>
    private static readonly string[] OneShotOverrideSwitches =
    [
        "/N", "/P", "/UC", "/WA", "/WSA", "/C", "/O", "/Debug", "/AppArch",
        "/UseHwLicenses", "/AppAutoCheckVersion", DisableLocalSpeechSwitch
    ];

    /// <summary>
    /// Stock stores DisableLocalSpeechToText=; we pass /DisableLocalSpeech on the client command line.
    /// Also honors a legacy switch already present in AdditionalParameters.
    /// </summary>
    public static string ResolveAdditionalParameters(BaseNode node)
    {
        var additional = node.AdditionalParameters?.Trim() ?? "";
        if (!node.DisableLocalSpeechToText)
            return additional;
        if (ContainsSwitch(additional, DisableLocalSpeechSwitch))
            return additional;
        return string.IsNullOrEmpty(additional)
            ? DisableLocalSpeechSwitch
            : additional + " " + DisableLocalSpeechSwitch;
    }

    /// <summary>
    /// Appends one-shot args; if one-shot repeats a known switch, that switch is removed from the base first.
    /// </summary>
    public static string MergeAdditionalParameters(string? baseAdditional, string? oneShotAdditional)
    {
        var shot = (oneShotAdditional ?? "").Trim();
        if (shot.Length == 0)
            return (baseAdditional ?? "").Trim();

        var bas = (baseAdditional ?? "").Trim();
        if (bas.Length == 0)
            return shot;

        foreach (var sw in OneShotOverrideSwitches)
        {
            if (ContainsSwitch(shot, sw))
                bas = RemoveSwitch(bas, sw);
        }

        bas = bas.Trim();
        return bas.Length == 0 ? shot : bas + " " + shot;
    }

    public static bool ContainsSwitch(string args, string switchName)
    {
        if (string.IsNullOrEmpty(args)) return false;
        var idx = args.IndexOf(switchName, StringComparison.OrdinalIgnoreCase);
        if (idx < 0) return false;
        var after = idx + switchName.Length;
        if (after >= args.Length) return true;
        var c = args[after];
        return c is ' ' or '"' or '+' or '-';
    }

    /// <summary>Removes switch and its optional +/- or following value (quoted or until next /).</summary>
    public static string RemoveSwitch(string args, string switchName)
    {
        if (string.IsNullOrEmpty(args) || string.IsNullOrEmpty(switchName))
            return args;

        var result = args;
        while (true)
        {
            var idx = result.IndexOf(switchName, StringComparison.OrdinalIgnoreCase);
            if (idx < 0)
                break;

            var after = idx + switchName.Length;
            if (after < result.Length)
            {
                var c = result[after];
                if (c is '+' or '-')
                    after++;
                else if (c == '"')
                {
                    after++;
                    while (after < result.Length)
                    {
                        if (result[after] == '"' && (after + 1 >= result.Length || result[after + 1] != '"'))
                        {
                            after++;
                            break;
                        }

                        if (result[after] == '"' && after + 1 < result.Length && result[after + 1] == '"')
                            after += 2;
                        else
                            after++;
                    }
                }
                else if (!char.IsWhiteSpace(c))
                {
                    // Unquoted value glued to switch (/OLow): consume until whitespace.
                    while (after < result.Length && !char.IsWhiteSpace(result[after]))
                        after++;
                }
                else
                {
                    // Space after switch: consume one unquoted value token (/O Low),
                    // but not the next switch (/Debug …).
                    var valueStart = after;
                    while (valueStart < result.Length && char.IsWhiteSpace(result[valueStart]))
                        valueStart++;
                    if (valueStart < result.Length && result[valueStart] != '/')
                    {
                        after = valueStart;
                        while (after < result.Length && !char.IsWhiteSpace(result[after]))
                            after++;
                    }
                }
            }

            while (after < result.Length && char.IsWhiteSpace(result[after]))
                after++;

            var before = result[..idx].TrimEnd();
            var rest = result[after..].TrimStart();
            result = string.IsNullOrEmpty(before)
                ? rest
                : string.IsNullOrEmpty(rest)
                    ? before
                    : before + " " + rest;
        }

        return result.Trim();
    }

    private static string Quote(string value)
    {
        var escaped = value.Replace("\"", "\"\"", StringComparison.Ordinal);
        return "\"" + escaped + "\"";
    }

    private static LaunchPlan Fail(LaunchTarget target, string error) => new()
    {
        Target = target,
        Error = error
    };
}
