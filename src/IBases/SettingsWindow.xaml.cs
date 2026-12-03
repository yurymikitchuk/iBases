using System.Collections.ObjectModel;
using System.Windows;
using IBases.Services;

namespace IBases;

public partial class SettingsWindow : Window
{
    private readonly UiPrefs _prefs;
    private readonly StartCfg _cfg;
    private bool _useHwLicensesTouched;

    private readonly ObservableCollection<string> _templates = new();
    private readonly ObservableCollection<string> _commonBases = new();
    private readonly ObservableCollection<SettingsVersionRow> _versions = new();

    public SettingsWindow(UiPrefs prefs)
    {
        _prefs = prefs;
        _cfg = StartCfgReader.Load();
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);
        LoadUi();
    }

    public static bool ShowDialog(Window owner, UiPrefs prefs)
    {
        var dlg = new SettingsWindow(prefs) { Owner = owner };
        return dlg.ShowDialog() == true;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
        => DialogWindow.CenterOnOwner(this);

    private void LoadUi()
    {
        DisplayAsTreeCheck.IsChecked = _prefs.DisplayAsTree;
        SortByNameCheck.IsChecked = _prefs.SortMode == ListSortMode.ByName;
        ShowConfiguratorCheck.IsChecked = _prefs.ShowConfigurator;
        ShowAboutCheck.IsChecked = _prefs.ShowAbout;
        ShowStatusBarCheck.IsChecked = _prefs.ShowStatusBar;
        AllowEditListCheck.IsChecked = _prefs.AllowEditInfoBaseList;

        _templates.Clear();
        foreach (var path in _cfg.ConfigurationTemplatesLocations
                     .Where(s => !string.IsNullOrWhiteSpace(s))
                     .Select(s => s.Trim()))
            _templates.Add(path);

        _commonBases.Clear();
        foreach (var path in _cfg.CommonInfoBases
                     .Where(s => !string.IsNullOrWhiteSpace(s))
                     .Select(s => s.Trim()))
            _commonBases.Add(path);

        _versions.Clear();
        foreach (var rule in _cfg.DefaultVersions)
        {
            if (string.IsNullOrWhiteSpace(rule.From) || string.IsNullOrWhiteSpace(rule.To))
                continue;
            _versions.Add(new SettingsVersionRow(rule.From, rule.To, rule.Arch));
        }

        UseHwLicensesCheck.IsChecked = _cfg.UseHwLicenses == true;
        UseHwLicensesCheck.Checked += (_, _) => _useHwLicensesTouched = true;
        UseHwLicensesCheck.Unchecked += (_, _) => _useHwLicensesTouched = true;
    }

    private void OnTemplatesClick(object sender, RoutedEventArgs e)
        => SettingsPathListWindow.Show(this, SettingsPathListKind.TemplateFolders, _templates);

    private void OnCommonBasesClick(object sender, RoutedEventArgs e)
        => SettingsPathListWindow.Show(this, SettingsPathListKind.CommonInfoBases, _commonBases);

    private void OnVersionsClick(object sender, RoutedEventArgs e)
        => SettingsVersionListWindow.Show(this, _versions);

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        try
        {
            _prefs.DisplayAsTree = DisplayAsTreeCheck.IsChecked == true;
            _prefs.SortMode = SortByNameCheck.IsChecked == true
                ? ListSortMode.ByName
                : ListSortMode.Manual;
            _prefs.ShowConfigurator = ShowConfiguratorCheck.IsChecked == true;
            _prefs.ShowAbout = ShowAboutCheck.IsChecked == true;
            _prefs.ShowStatusBar = ShowStatusBarCheck.IsChecked == true;
            _prefs.AllowEditInfoBaseList = AllowEditListCheck.IsChecked == true;
            _prefs.Save();

            ApplyCfgFromUi();
            StartCfgWriter.SaveUserCfg(_cfg);

            DialogResult = true;
            Close();
        }
        catch (Exception ex)
        {
            AppMessageWindow.Show(this,
                "Не удалось сохранить настройки:\n" + ex.Message,
                Title);
        }
    }

    private void ApplyCfgFromUi()
    {
        _cfg.ConfigurationTemplatesLocations.Clear();
        foreach (var path in _templates)
            _cfg.ConfigurationTemplatesLocations.Add(path);

        _cfg.CommonInfoBases.Clear();
        foreach (var path in _commonBases)
            _cfg.CommonInfoBases.Add(path);

        _cfg.DefaultVersions.Clear();
        foreach (var row in _versions)
        {
            _cfg.DefaultVersions.Add(new DefaultVersionRule
            {
                From = row.From,
                To = row.To,
                Arch = row.Arch
            });
        }

        if (_useHwLicensesTouched || _cfg.UseHwLicenses != null)
            _cfg.UseHwLicenses = UseHwLicensesCheck.IsChecked == true;
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
