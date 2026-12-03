using System.Windows;
using System.Windows.Controls;
using IBases.Models;
using IBases.Services;

namespace IBases;

public partial class MaintenanceWindow : Window
{
    private const double MinVisibleBarShare = 0.04;

    private readonly BaseNode _node;
    private readonly UiPrefs _prefs;
    private IReadOnlyList<string> _localDirs = Array.Empty<string>();
    private IReadOnlyList<string> _roamingDirs = Array.Empty<string>();

    public MaintenanceWindow(BaseNode node, UiPrefs prefs)
    {
        _node = node;
        _prefs = prefs;
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);
        Title = "Обслуживание — " + node.Title;
        TitleText.Text = node.Title;
        ConnectText.Text = string.IsNullOrWhiteSpace(node.ConnectString)
            ? "не указано"
            : node.ConnectString.Trim();
        // Fill before ShowDialog so SizeToContent / first frame are stable (no post-show flicker).
        RefreshPlatform();
        RefreshCache();
    }

    public static void Show(Window owner, BaseNode node, UiPrefs prefs)
    {
        var dlg = new MaintenanceWindow(node, prefs) { Owner = owner };
        dlg.ShowDialog();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        DialogWindow.CenterOnOwner(this);
        ClearLocalButton.Focus();
    }

    private void RefreshPlatform()
    {
        var cfg = StartCfgReader.Load();
        var requested = (_node.Version ?? "").Trim();
        var mapped = cfg.ResolveDefaultVersion(requested);
        var arch = PlatformLocator.ResolveAppArch(_node.AppArchField, _node.AdditionalParameters);
        var archLabel = FormatArch(arch);

        if (string.IsNullOrEmpty(requested))
        {
            RequestedVersionText.Text = "авто · " + archLabel;
        }
        else if (!string.IsNullOrEmpty(mapped)
                 && !mapped.Equals(requested, StringComparison.OrdinalIgnoreCase))
        {
            RequestedVersionText.Text = requested + " → " + mapped + " · " + archLabel;
        }
        else
        {
            RequestedVersionText.Text = requested + " · " + archLabel;
        }

        var platform = PlatformLocator.FindBest(_node.Version, arch, _prefs, cfg);
        if (platform is null)
        {
            ResolvedVersionText.Text = "не найдена";
            PlatformWarningText.Text =
                "Подходящая платформа 1С не установлена. Запуск «1С:Предприятие» / «Конфигуратор» для этой базы сейчас не удастся.";
            PlatformWarningText.Visibility = Visibility.Visible;
            return;
        }

        var bit = platform.Is64Bit ? "x64" : "x86";
        ResolvedVersionText.Text = platform.VersionFolder + " · " + bit;
        PlatformWarningText.Visibility = Visibility.Collapsed;
        PlatformWarningText.Text = string.Empty;
    }

    private static string FormatArch(AppArch arch) => arch switch
    {
        AppArch.X86 => "x86",
        AppArch.X86Preferred => "x86_prt",
        AppArch.X86_64 => "x86_64",
        AppArch.X86_64Preferred => "x86_64_prt",
        _ => "разрядность авто"
    };

    private void RefreshCache()
    {
        _localDirs = InfoBaseCacheService.EnumerateLocalDirs(_node.Id);
        _roamingDirs = InfoBaseCacheService.EnumerateRoamingDirs(_node.Id);

        var localBytes = InfoBaseCacheService.MeasureBytes(_localDirs);
        var roamingBytes = InfoBaseCacheService.MeasureBytes(_roamingDirs);
        var maxBytes = Math.Max(localBytes, roamingBytes);

        LocalSizeText.Text = _localDirs.Count == 0
            ? "нет"
            : InfoBaseCacheService.FormatSize(localBytes);
        RoamingSizeText.Text = _roamingDirs.Count == 0
            ? "нет"
            : InfoBaseCacheService.FormatSize(roamingBytes);

        SetSizeBar(LocalSizeFillCol, LocalSizeRestCol, localBytes, maxBytes);
        SetSizeBar(RoamingSizeFillCol, RoamingSizeRestCol, roamingBytes, maxBytes);

        var localPath = InfoBaseCacheService.FirstExistingDir(_localDirs);
        var roamingPath = InfoBaseCacheService.FirstExistingDir(_roamingDirs);

        LocalPathBox.Text = localPath ?? string.Empty;
        RoamingPathBox.Text = roamingPath ?? string.Empty;

        var hasLocal = localPath is not null;
        var hasRoaming = roamingPath is not null;

        ClearLocalButton.IsEnabled = hasLocal;
        OpenLocalButton.IsEnabled = hasLocal;
        ClearRoamingButton.IsEnabled = hasRoaming;
        OpenRoamingButton.IsEnabled = hasRoaming;
    }

    private static void SetSizeBar(
        ColumnDefinition fillCol,
        ColumnDefinition restCol,
        long bytes,
        long maxBytes)
    {
        if (bytes <= 0 || maxBytes <= 0)
        {
            fillCol.Width = new GridLength(0, GridUnitType.Star);
            restCol.Width = new GridLength(1, GridUnitType.Star);
            return;
        }

        var share = Math.Max(MinVisibleBarShare, (double)bytes / maxBytes);
        if (share > 1)
            share = 1;

        fillCol.Width = new GridLength(share, GridUnitType.Star);
        restCol.Width = new GridLength(1 - share, GridUnitType.Star);
    }

    private void OnOpenLocalClick(object sender, RoutedEventArgs e)
        => ShellReveal.OpenPath(this, LocalPathBox.Text);

    private void OnOpenRoamingClick(object sender, RoutedEventArgs e)
        => ShellReveal.OpenPath(this, RoamingPathBox.Text);

    private void OnClearLocalClick(object sender, RoutedEventArgs e)
        => ClearCache(
            clearLocal: true,
            clearRoaming: false,
            emptyMessage: "Кэш конфигурации не найден.",
            confirmMessage:
                "Очистить кэш конфигурации для этой базы?\n\n"
                + "Данные информационной базы и настройки входа не удаляются.\n"
                + "Если база открыта в 1С — закройте её и повторите.");

    private void OnClearRoamingClick(object sender, RoutedEventArgs e)
        => ClearCache(
            clearLocal: false,
            clearRoaming: true,
            emptyMessage: "Настройки входа не найдены.",
            confirmMessage:
                "Очистить настройки входа для этой базы?\n\n"
                + "Данные информационной базы не удаляются. При следующем запуске 1С может снова спросить логин.\n"
                + "Если база открыта в 1С — закройте её и повторите.");

    private void ClearCache(
        bool clearLocal,
        bool clearRoaming,
        string emptyMessage,
        string confirmMessage)
    {
        var dirs = clearLocal ? _localDirs : _roamingDirs;
        if (dirs.Count == 0)
        {
            AppMessageWindow.Show(this, emptyMessage, Title);
            return;
        }

        if (!AppConfirmWindow.Confirm(this, confirmMessage, Title))
            return;

        var (deleted, error) = InfoBaseCacheService.Clear(_node.Id, clearLocal, clearRoaming);
        RefreshCache();

        if (!string.IsNullOrEmpty(error))
        {
            AppMessageWindow.Show(this,
                deleted > 0
                    ? "Часть файлов удалена, но возникла ошибка:\n" + error
                    : "Не удалось очистить:\n" + error
                      + "\n\nВозможно, база запущена — закройте 1С и повторите.",
                Title);
            return;
        }

        if (deleted == 0)
            AppMessageWindow.Show(this, emptyMessage, Title);
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
        => Close();
}
