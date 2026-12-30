using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;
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
        DataObject.AddPastingHandler(RememberRecentCountBox, OnRememberRecentCountPasting);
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
        var recentCount = RecentBases.ClampCount(_prefs.RememberRecentCount);
        RememberRecentCheck.IsChecked = recentCount > 0;
        RememberRecentCountBox.Text = (recentCount > 0 ? recentCount : RecentBases.DefaultCount).ToString();
        RefreshRememberRecentUi();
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
            int recentCount;
            if (RememberRecentCheck.IsChecked != true)
            {
                recentCount = 0;
            }
            else if (!TryReadRememberRecentCount(out recentCount))
            {
                AppMessageWindow.Show(this,
                    "Укажите число от 1 до 99.",
                    Title);
                RememberRecentCountBox.Focus();
                RememberRecentCountBox.SelectAll();
                return;
            }

            _prefs.RememberRecentCount = recentCount;
            RecentBases.Trim(_prefs);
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

    private void OnClearRecentClick(object sender, RoutedEventArgs e)
    {
        if (!AppConfirmWindow.Confirm(this,
                "Очистить список последних выбранных информационных баз?",
                Title))
            return;

        _prefs.RecentIds = [];
        _prefs.Save();
        RefreshRememberRecentUi();
    }

    private void OnRememberRecentCheckChanged(object sender, RoutedEventArgs e)
        => RefreshRememberRecentUi();

    private void RefreshRememberRecentUi()
    {
        var on = RememberRecentCheck.IsChecked == true;
        RememberRecentCountField.IsEnabled = on;
        RememberRecentCountBox.IsEnabled = on;
        RememberRecentCountUpButton.IsEnabled = on;
        RememberRecentCountDownButton.IsEnabled = on;
        ClearRecentButton.IsEnabled = on && RecentBases.HasRemembered(_prefs);
    }

    private void OnRememberRecentCountUpClick(object sender, RoutedEventArgs e)
        => StepRememberRecentCount(1);

    private void OnRememberRecentCountDownClick(object sender, RoutedEventArgs e)
        => StepRememberRecentCount(-1);

    private void OnRememberRecentCountPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Up)
        {
            StepRememberRecentCount(1);
            e.Handled = true;
        }
        else if (e.Key == Key.Down)
        {
            StepRememberRecentCount(-1);
            e.Handled = true;
        }
    }

    private void OnRememberRecentCountPreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (RememberRecentCheck.IsChecked != true)
            return;
        StepRememberRecentCount(e.Delta > 0 ? 1 : -1);
        e.Handled = true;
    }

    private void StepRememberRecentCount(int delta)
    {
        if (RememberRecentCheck.IsChecked != true)
            return;

        var current = TryReadRememberRecentCount(out var parsed)
            ? parsed
            : RecentBases.DefaultCount;
        var next = Math.Clamp(current + delta, 1, RecentBases.MaxCount);
        RememberRecentCountBox.Text = next.ToString();
        RememberRecentCountBox.SelectAll();
        RememberRecentCountBox.Focus();
    }

    private void OnRememberRecentCountPreviewTextInput(object sender, TextCompositionEventArgs e)
        => e.Handled = e.Text.Any(c => !char.IsDigit(c));

    private void OnRememberRecentCountPasting(object sender, DataObjectPastingEventArgs e)
    {
        if (!e.DataObject.GetDataPresent(DataFormats.UnicodeText, true)
            && !e.DataObject.GetDataPresent(DataFormats.Text, true))
        {
            e.CancelCommand();
            return;
        }

        var text = ((e.DataObject.GetData(DataFormats.UnicodeText, true)
                     ?? e.DataObject.GetData(DataFormats.Text, true)) as string ?? "").Trim();
        if (text.Length == 0 || text.Any(c => !char.IsDigit(c)))
            e.CancelCommand();
    }

    private bool TryReadRememberRecentCount(out int count)
    {
        count = RecentBases.DefaultCount;
        var text = (RememberRecentCountBox.Text ?? "").Trim();
        if (text.Length == 0)
            return false;
        if (!int.TryParse(text, out var parsed))
            return false;
        if (parsed < 1 || parsed > RecentBases.MaxCount)
            return false;
        count = parsed;
        return true;
    }
}
