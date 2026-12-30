using IBases.Models;
using IBases.Services;
using Xunit;

namespace IBases.Tests;

public class LaunchBuilderTests
{
    [Fact]
    public void ConnectInfo_parses_file_server_and_ws()
    {
        Assert.True(ConnectInfo.TryParse("File=\"D:\\Bases\\Demo\";", out var file));
        Assert.Equal(ConnectInfo.ConnectKind.File, file.Kind);
        Assert.Equal(@"D:\Bases\Demo", file.FilePath);

        Assert.True(ConnectInfo.TryParse("Srvr=\"SRV:1541\";Ref=\"Ext\";", out var srv));
        Assert.Equal(ConnectInfo.ConnectKind.Server, srv.Kind);
        Assert.Equal(@"SRV:1541\Ext", srv.ServerPath);

        Assert.True(ConnectInfo.TryParse("ws=\"https://host/base\";", out var ws));
        Assert.Equal(ConnectInfo.ConnectKind.Web, ws.Kind);
        Assert.Equal("https://host/base", ws.WebUrl);
    }

    [Fact]
    public void BuildArgs_file_enterprise_with_low_speed()
    {
        ConnectInfo.TryParse("File=\"D:\\Bases\\Demo\";", out var connect);
        var args = LaunchBuilder.BuildArgs("ENTERPRISE", connect, lowSpeed: true, "/Debug");
        Assert.Equal("ENTERPRISE /F\"D:\\Bases\\Demo\" /O Low /Debug", args);
    }

    [Fact]
    public void BuildArgs_single_O_additional_overrides_card_Low()
    {
        // B6: card ClientConnectionSpeed=Low must not stack a second /O beside Additional/one-shot.
        ConnectInfo.TryParse("File=\"D:\\Bases\\Demo\";", out var connect);
        var args = LaunchBuilder.BuildArgs("ENTERPRISE", connect, lowSpeed: true, "/O Normal");
        Assert.Equal("ENTERPRISE /F\"D:\\Bases\\Demo\" /O Normal", args);
        Assert.DoesNotContain("/O Low", args, StringComparison.OrdinalIgnoreCase);

        var merged = LaunchBuilder.MergeAdditionalParameters("/O Low", "/O Normal");
        var oneShot = LaunchBuilder.BuildArgs("ENTERPRISE", connect, lowSpeed: true, merged);
        Assert.Equal("ENTERPRISE /F\"D:\\Bases\\Demo\" /O Normal", oneShot);
    }

    [Fact]
    public void ResolveAppArch_one_shot_overrides_card_field()
    {
        // B7: «Запуск с параметрами» /AppArch must win before FindBest.
        var merged = LaunchBuilder.MergeAdditionalParameters("/Debug", "/AppArch x86_64");
        Assert.Equal(AppArch.X86_64, PlatformLocator.ResolveAppArch("x86", merged));

        var keepCard = LaunchBuilder.MergeAdditionalParameters("/Debug", "/UC\"1\"");
        Assert.Equal(AppArch.X86, PlatformLocator.ResolveAppArch("x86", keepCard));
    }

    [Fact]
    public void BuildArgs_uses_IBName_without_saved_user()
    {
        ConnectInfo.TryParse("File=\"D:\\Bases\\Demo\";", out var connect);
        var args = LaunchBuilder.BuildArgs(
            "ENTERPRISE",
            connect,
            lowSpeed: false,
            additionalParameters: null,
            useWindowsAuth: true,
            useWebServerOsAuth: false,
            listName: "Demo (File=\"D:\\Bases\\Demo\")");
        Assert.Equal(
            "ENTERPRISE /IBName\"Demo (File=\"\"D:\\Bases\\Demo\"\")\" /WSA-",
            args);
        Assert.DoesNotContain("/N", args, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildArgs_WA0_adds_WA_minus()
    {
        ConnectInfo.TryParse("File=\"D:\\Bases\\Demo\";", out var connect);
        var args = LaunchBuilder.BuildArgs(
            "ENTERPRISE",
            connect,
            lowSpeed: false,
            additionalParameters: null,
            useWindowsAuth: false,
            listName: "Demo");
        Assert.Equal("ENTERPRISE /IBName\"Demo\" /WA-", args);
    }

    [Fact]
    public void BuildArgs_keeps_explicit_N_from_additional()
    {
        ConnectInfo.TryParse("File=\"D:\\Bases\\Demo\";", out var connect);
        var args = LaunchBuilder.BuildArgs(
            "ENTERPRISE",
            connect,
            lowSpeed: false,
            additionalParameters: "/N\"Ivan\" /WA-",
            useWindowsAuth: false,
            listName: "Demo");
        Assert.Equal("ENTERPRISE /IBName\"Demo\" /N\"Ivan\" /WA-", args);
    }

    [Fact]
    public void MergeAdditionalParameters_empty_one_shot_keeps_base()
        => Assert.Equal("/Debug", LaunchBuilder.MergeAdditionalParameters("/Debug", "  "));

    [Fact]
    public void MergeAdditionalParameters_one_shot_overrides_N_and_appends()
    {
        var merged = LaunchBuilder.MergeAdditionalParameters(
            "/N\"Old\" /Debug",
            "/N\"New\" /UC\"42\"");
        Assert.Equal("/Debug /N\"New\" /UC\"42\"", merged);
    }

    [Fact]
    public void RemoveSwitch_handles_quoted_value_and_WA_sign()
    {
        Assert.Equal("/Debug", LaunchBuilder.RemoveSwitch("/N\"Ivan\" /Debug", "/N"));
        Assert.Equal("/N\"Ivan\"", LaunchBuilder.RemoveSwitch("/N\"Ivan\" /WA-", "/WA"));
        // Spaced unquoted value (/O Low) must not leave a stray "Low".
        Assert.Equal("", LaunchBuilder.RemoveSwitch("/O Low", "/O"));
        Assert.Equal("/Debug", LaunchBuilder.RemoveSwitch("/O Low /Debug", "/O"));
        Assert.Equal("/O Low", LaunchBuilder.RemoveSwitch("/Debug /O Low", "/Debug"));
    }

    [Fact]
    public void SavedUserStore_reads_def_usr_jsonish()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-def-" + Guid.NewGuid().ToString("N") + ".usr");
        try
        {
            File.WriteAllText(path, "{\"Администратор\"}", new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            Assert.True(SavedUserStore.TryReadDefUsr(path, out var name));
            Assert.Equal("Администратор", name);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void SavedUserStore_reads_lognhist_first_user()
    {
        var path = Path.Combine(Path.GetTempPath(), "ibases-hist-" + Guid.NewGuid().ToString("N") + ".reg");
        try
        {
            var body = "{0,0,\"\",\"\",0,1,\r\n{0,2,\r\n{\"Первый\",\"Второй\"}\r\n}\r\n}";
            File.WriteAllText(path, body, new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
            Assert.True(SavedUserStore.TryReadLognhist(path, out var name));
            Assert.Equal("Первый", name);
        }
        finally
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }

    [Fact]
    public void BuildArgs_server_designer()
    {
        ConnectInfo.TryParse("Srvr=\"SRV\";Ref=\"Ext\";", out var connect);
        var args = LaunchBuilder.BuildArgs("DESIGNER", connect, lowSpeed: false, null);
        Assert.Equal("DESIGNER /S\"SRV\\Ext\"", args);
    }

    [Fact]
    public void ResolveMode_menu_override_wins_else_v8i_else_default_app_else_thin()
    {
        Assert.Equal(ClientAppMode.ThickClient,
            LaunchBuilder.ResolveMode(ClientAppMode.ThickClient, ClientAppMode.ThinClient));
        Assert.Equal(ClientAppMode.WebClient,
            LaunchBuilder.ResolveMode(ClientAppMode.Auto, ClientAppMode.WebClient));
        Assert.Equal(ClientAppMode.ThickClient,
            LaunchBuilder.ResolveMode(ClientAppMode.Auto, ClientAppMode.Auto, ClientAppMode.ThickClient));
        Assert.Equal(ClientAppMode.ThinClient,
            LaunchBuilder.ResolveMode(ClientAppMode.Auto, ClientAppMode.Auto));
        Assert.True(LaunchBuilder.UseAppAutoCheckMode(ClientAppMode.Auto, ClientAppMode.Auto));
        Assert.False(LaunchBuilder.UseAppAutoCheckMode(ClientAppMode.ThickClient, ClientAppMode.Auto));
        Assert.False(LaunchBuilder.UseAppAutoCheckMode(ClientAppMode.Auto, ClientAppMode.ThinClient));
    }

    [Fact]
    public void BuildEnterprise_auto_uses_thin_and_AppAutoCheckMode()
    {
        var prefs = new UiPrefs();
        var node = new BaseNode
        {
            Id = "1",
            Title = "Demo",
            ConnectString = "File=\"D:\\Bases\\Demo\"",
            Kind = BaseNodeKind.InfoBase,
            Version = "8.3",
            AppMode = ClientAppMode.Auto
        };

        var plan = LaunchBuilder.BuildEnterprise(node, ClientAppMode.Auto, prefs, new StartCfg());
        Assert.True(plan.Ok, plan.Error);
        Assert.False(plan.IsWebBrowser);
        Assert.Contains("1cv8c.exe", plan.ExecutablePath!, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("ENTERPRISE /F", plan.Arguments);
        Assert.Contains("/AppAutoCheckMode", plan.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/UseHwLicenses-", plan.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/AppAutoCheckVersion+", plan.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.True(plan.TolerateImmediateExit); // B8: auto-check handoff
    }

    [Fact]
    public void BuildEnterprise_explicit_mode_does_not_tolerate_fast_exit_without_version_plus()
    {
        // B8: without auto-check handoff flags, fast-exit stays an error signal.
        var prefs = new UiPrefs();
        var node = new BaseNode
        {
            Id = "1",
            Title = "Demo",
            ConnectString = "File=\"D:\\Bases\\Demo\"",
            Kind = BaseNodeKind.InfoBase,
            Version = "8.3.26.1581",
            AppMode = ClientAppMode.ThinClient,
            AppArchField = "x86"
        };

        var plan = LaunchBuilder.BuildEnterprise(node, ClientAppMode.ThinClient, prefs, new StartCfg());
        if (!plan.Ok)
            return; // full build may be absent

        Assert.DoesNotContain("/AppAutoCheckMode", plan.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/AppAutoCheckVersion-", plan.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.False(plan.TolerateImmediateExit);
    }

    [Fact]
    public void EvaluateHandoff_exited_pid_without_tolerate_is_failure()
    {
        // Real handoff: first 1cv8 PID is already dead when Idle finishes.
        using var process = StartAndWaitForExit();
        Assert.False(LaunchPlan.EvaluateHandoff(process, tolerateImmediateExit: false));
    }

    [Fact]
    public void EvaluateHandoff_exited_pid_with_tolerate_is_success_B8()
    {
        using var process = StartAndWaitForExit();
        Assert.True(LaunchPlan.EvaluateHandoff(process, tolerateImmediateExit: true));
    }

    private static System.Diagnostics.Process StartAndWaitForExit()
    {
        var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
        {
            FileName = Path.Combine(Environment.SystemDirectory, "where.exe"),
            Arguments = "zzznosuch_ibases_b8_handoff",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        });
        Assert.NotNull(process);
        Assert.True(process!.WaitForExit(5_000));
        process.Refresh();
        Assert.True(process.HasExited);
        return process;
    }

    [Fact]
    public void BuildEnterprise_one_shot_AppArch_reaches_cmdline()
    {
        // B7: one-shot /AppArch is merged into args; exe follows ResolveAppArch(merged).
        var prefs = new UiPrefs();
        var node = new BaseNode
        {
            Id = "1",
            Title = "Demo",
            ConnectString = "File=\"D:\\Bases\\Demo\"",
            Kind = BaseNodeKind.InfoBase,
            Version = "8.3",
            AppMode = ClientAppMode.ThinClient,
            AppArchField = "x86"
        };

        var plan = LaunchBuilder.BuildEnterprise(
            node,
            ClientAppMode.ThinClient,
            prefs,
            new StartCfg(),
            oneShotAdditional: "/AppArch x86_64");
        if (!plan.Ok)
        {
            // x64 platform may be absent — still assert merge path used for arch.
            var merged = LaunchBuilder.MergeAdditionalParameters(
                LaunchBuilder.ResolveAdditionalParameters(node),
                "/AppArch x86_64");
            Assert.Equal(AppArch.X86_64, PlatformLocator.ResolveAppArch(node.AppArchField, merged));
            return;
        }

        Assert.Contains("/AppArch", plan.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("x86_64", plan.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.True(
            plan.ExecutablePath!.Contains("x64", StringComparison.OrdinalIgnoreCase)
            || plan.Platform!.Is64Bit);
    }

    [Fact]
    public void BuildEnterprise_auto_uses_DefaultApp_thick_with_AppAutoCheckMode()
    {
        var prefs = new UiPrefs();
        var node = new BaseNode
        {
            Id = "1",
            Title = "Demo",
            ConnectString = "File=\"D:\\Bases\\Demo\"",
            Kind = BaseNodeKind.InfoBase,
            Version = "8.3",
            AppMode = ClientAppMode.Auto,
            DefaultAppMode = ClientAppMode.ThickClient
        };

        var plan = LaunchBuilder.BuildEnterprise(node, ClientAppMode.Auto, prefs);
        Assert.True(plan.Ok, plan.Error);
        Assert.Contains("1cv8.exe", plan.ExecutablePath!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("1cv8c.exe", plan.ExecutablePath!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/AppAutoCheckMode", plan.Arguments, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildEnterprise_explicit_mode_skips_AppAutoCheckMode()
    {
        var prefs = new UiPrefs();
        var node = new BaseNode
        {
            Id = "1",
            Title = "Demo",
            ConnectString = "File=\"D:\\Bases\\Demo\"",
            Kind = BaseNodeKind.InfoBase,
            Version = "8.3",
            AppMode = ClientAppMode.Auto
        };

        var plan = LaunchBuilder.BuildEnterprise(node, ClientAppMode.ThinClient, prefs);
        Assert.True(plan.Ok, plan.Error);
        Assert.Contains("1cv8c.exe", plan.ExecutablePath!, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("/AppAutoCheckMode", plan.Arguments, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AppendCommonClientSwitches_hw_and_version_rules()
    {
        Assert.Equal("/UseHwLicenses-", LaunchBuilder.ResolveUseHwLicensesSwitch(null));
        Assert.Equal("/UseHwLicenses-", LaunchBuilder.ResolveUseHwLicensesSwitch(false));
        Assert.Equal("/UseHwLicenses+", LaunchBuilder.ResolveUseHwLicensesSwitch(true));

        Assert.True(LaunchBuilder.IsFullPlatformVersion("8.3.26.1581"));
        Assert.False(LaunchBuilder.IsFullPlatformVersion("8.3"));
        Assert.False(LaunchBuilder.IsFullPlatformVersion(""));

        Assert.True(LaunchBuilder.UseAppAutoCheckVersion("8.3"));
        Assert.True(LaunchBuilder.UseAppAutoCheckVersion(""));
        Assert.False(LaunchBuilder.UseAppAutoCheckVersion("8.3.26.1581"));

        var cfg = new StartCfg();
        cfg.DefaultVersions.Add(new DefaultVersionRule { From = "8.3", To = "8.3.26.1581" });
        Assert.False(LaunchBuilder.UseAppAutoCheckVersion("8.3", cfg));

        cfg.UseHwLicenses = true;
        var withHw = LaunchBuilder.AppendCommonClientSwitches("ENTERPRISE /F\"D:\\x\"", null, "8.3", cfg);
        Assert.Contains("/UseHwLicenses+", withHw, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/AppAutoCheckVersion-", withHw, StringComparison.OrdinalIgnoreCase);

        var keepAdditional = LaunchBuilder.AppendCommonClientSwitches(
            "ENTERPRISE /UseHwLicenses+",
            "/AppAutoCheckVersion-",
            "",
            null);
        Assert.Equal("ENTERPRISE /UseHwLicenses+", keepAdditional);
    }

    [Fact]
    public void BuildDesigner_uses_thick_exe()
    {
        var prefs = new UiPrefs();
        var node = new BaseNode
        {
            Id = "1",
            Title = "Demo",
            ConnectString = "File=\"D:\\Bases\\Demo\"",
            Kind = BaseNodeKind.InfoBase,
            Version = "8.3"
        };

        var plan = LaunchBuilder.BuildDesigner(node, prefs, new StartCfg());
        Assert.True(plan.Ok, plan.Error);
        Assert.Contains("1cv8.exe", plan.ExecutablePath!, StringComparison.OrdinalIgnoreCase);
        Assert.StartsWith("DESIGNER /F", plan.Arguments);
        Assert.DoesNotContain("/N", plan.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/UseHwLicenses-", plan.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/AppAutoCheckVersion+", plan.Arguments, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildEnterprise_does_not_pass_saved_user_even_when_def_usr_exists()
    {
        // TradeNew has %APPDATA%\1C\1cv8\<ID>\def.usr; stock launch must not inject /N.
        var prefs = new UiPrefs();
        var node = new BaseNode
        {
            Id = "e0166efb-6785-43f5-b043-cec537af58a9",
            Title = "ABC.Управление торговлей для Беларуси (Srvr=\"1Cserver-vel\";Ref=\"TradeNew\")",
            ConnectString = "Srvr=\"1Cserver-vel\";Ref=\"TradeNew\";",
            Kind = BaseNodeKind.InfoBase,
            Version = "8.3.10",
            AppMode = ClientAppMode.Auto
        };

        var plan = LaunchBuilder.BuildEnterprise(node, ClientAppMode.Auto, prefs, new StartCfg());
        if (!plan.Ok)
            return;

        Assert.DoesNotContain("/N", plan.Arguments, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildEnterprise_keeps_additional_N()
    {
        var prefs = new UiPrefs();
        var node = new BaseNode
        {
            Id = "e0166efb-6785-43f5-b043-cec537af58a9",
            Title = "Demo",
            ConnectString = "File=\"D:\\Bases\\Demo\"",
            Kind = BaseNodeKind.InfoBase,
            Version = "8.3",
            AppMode = ClientAppMode.ThinClient,
            AdditionalParameters = "/N\"Ivan\""
        };

        var plan = LaunchBuilder.BuildEnterprise(node, ClientAppMode.ThinClient, prefs, new StartCfg());
        Assert.True(plan.Ok, plan.Error);
        Assert.Contains("/N\"Ivan\"", plan.Arguments, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildEnterprise_one_shot_N_reaches_cmdline()
    {
        var prefs = new UiPrefs();
        var node = new BaseNode
        {
            Id = "1",
            Title = "Demo",
            ConnectString = "File=\"D:\\Bases\\Demo\"",
            Kind = BaseNodeKind.InfoBase,
            Version = "8.3",
            AppMode = ClientAppMode.ThinClient
        };

        var plan = LaunchBuilder.BuildEnterprise(
            node,
            ClientAppMode.ThinClient,
            prefs,
            new StartCfg(),
            oneShotAdditional: "/N\"Петров\" /P\"x\"");
        Assert.True(plan.Ok, plan.Error);
        Assert.Contains("/N\"Петров\"", plan.Arguments, StringComparison.Ordinal);
        Assert.Contains("/P\"x\"", plan.Arguments, StringComparison.Ordinal);
    }

    [Fact]
    public void BuildEnterprise_full_version_disables_AppAutoCheckVersion()
    {
        var prefs = new UiPrefs();
        var node = new BaseNode
        {
            Id = "1",
            Title = "Demo",
            ConnectString = "File=\"D:\\Bases\\Demo\"",
            Kind = BaseNodeKind.InfoBase,
            Version = "8.3.26.1581",
            AppMode = ClientAppMode.ThinClient
        };
        var cfg = new StartCfg { UseHwLicenses = false };
        var plan = LaunchBuilder.BuildEnterprise(node, ClientAppMode.ThinClient, prefs, cfg);
        if (!plan.Ok)
        {
            // Full build may be absent on the machine — still assert switch helpers via Append.
            var args = LaunchBuilder.AppendCommonClientSwitches("ENTERPRISE", null, "8.3.26.1581", cfg);
            Assert.Contains("/AppAutoCheckVersion-", args, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("/UseHwLicenses-", args, StringComparison.OrdinalIgnoreCase);
            return;
        }

        Assert.Contains("/AppAutoCheckVersion-", plan.Arguments, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("/UseHwLicenses-", plan.Arguments, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildEnterprise_web_client_opens_browser_url()
    {
        var prefs = new UiPrefs();
        var node = new BaseNode
        {
            Id = "1",
            Title = "Web",
            ConnectString = "ws=\"https://example/base\"",
            Kind = BaseNodeKind.InfoBase,
            AppMode = ClientAppMode.WebClient
        };

        var plan = LaunchBuilder.BuildEnterprise(node, ClientAppMode.WebClient, prefs);
        Assert.True(plan.Ok, plan.Error);
        Assert.True(plan.IsWebBrowser);
        Assert.Equal("https://example/base", plan.Url);
    }

    [Fact]
    public void PlatformLocator_VersionMatches_prefix()
    {
        Assert.True(PlatformLocator.VersionMatches("8.3.26.1581", "8.3"));
        Assert.True(PlatformLocator.VersionMatches("8.3.26.1581", "8.3.26"));
        Assert.False(PlatformLocator.VersionMatches("8.3.26.1581", "8.2"));
    }

    [Fact]
    public void NavigationLink_normalizes_external_schemes()
    {
        Assert.True(NavigationLink.TryNormalize("  e1c://server/base#e1cib/data/X  ", out var e1c, out var err));
        Assert.Null(err);
        Assert.Equal("e1c://server/base#e1cib/data/X", e1c);

        Assert.True(NavigationLink.TryNormalize("\"https://host/base\"", out var https, out _));
        Assert.Equal("https://host/base", https);

        Assert.False(NavigationLink.TryNormalize("e1cib/data/Doc", out _, out var relativeErr));
        Assert.Contains("внешнюю", relativeErr, StringComparison.OrdinalIgnoreCase);

        Assert.False(NavigationLink.TryNormalize("   ", out _, out var emptyErr));
        Assert.Equal("Укажите ссылку.", emptyErr);
    }

    [Fact]
    public void BuildUrlNavigate_builds_enterprise_url_args()
    {
        var prefs = new UiPrefs();
        // Without an installed platform this fails — assert arg shape via Quote path when platform exists,
        // otherwise only validate rejection of bad links.
        var bad = LaunchBuilder.BuildUrlNavigate("e1cib/data/X", prefs);
        Assert.False(bad.Ok);
        Assert.Contains("внешнюю", bad.Error, StringComparison.OrdinalIgnoreCase);

        var plan = LaunchBuilder.BuildUrlNavigate("e1c://filev/C:/Bases/Demo#e1cib/data/X", prefs);
        if (!plan.Ok)
        {
            Assert.Contains("платформ", plan.Error, StringComparison.OrdinalIgnoreCase);
            return;
        }

        Assert.False(plan.IsWebBrowser);
        Assert.Equal("ENTERPRISE /url\"e1c://filev/C:/Bases/Demo#e1cib/data/X\"", plan.Arguments);
        Assert.NotNull(plan.ExecutablePath);
        Assert.True(File.Exists(plan.ExecutablePath));
    }

    [Fact]
    public void ResolveAdditionalParameters_adds_DisableLocalSpeech_from_v8i_flag()
    {
        var node = new BaseNode
        {
            Id = "1",
            Title = "Demo",
            Kind = BaseNodeKind.InfoBase,
            AdditionalParameters = "/Debug",
            DisableLocalSpeechToText = true
        };
        Assert.Equal("/Debug /DisableLocalSpeech", LaunchBuilder.ResolveAdditionalParameters(node));
    }

    [Fact]
    public void ResolveAdditionalParameters_does_not_duplicate_legacy_switch()
    {
        var node = new BaseNode
        {
            Id = "1",
            Title = "Demo",
            Kind = BaseNodeKind.InfoBase,
            AdditionalParameters = "/DisableLocalSpeech /Debug",
            DisableLocalSpeechToText = true
        };
        Assert.Equal("/DisableLocalSpeech /Debug", LaunchBuilder.ResolveAdditionalParameters(node));
    }
}
