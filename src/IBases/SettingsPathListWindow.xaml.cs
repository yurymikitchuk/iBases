using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using IBases.Services;
using Microsoft.Win32;

namespace IBases;

public enum SettingsPathListKind
{
    TemplateFolders,
    CommonInfoBases
}

public partial class SettingsPathListWindow : Window
{
    private readonly SettingsPathListKind _kind;
    private readonly ObservableCollection<string> _items;

    public SettingsPathListWindow(
        SettingsPathListKind kind,
        ObservableCollection<string> items)
    {
        _kind = kind;
        _items = items;
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);

        Title = kind == SettingsPathListKind.TemplateFolders
            ? "Каталоги шаблонов конфигураций и обновлений"
            : "Списки общих информационных баз";

        ItemsList.ItemsSource = _items;
        UpdateCommands();
    }

    public static void Show(Window owner, SettingsPathListKind kind, ObservableCollection<string> items)
    {
        var dlg = new SettingsPathListWindow(kind, items) { Owner = owner };
        dlg.ShowDialog();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        DialogWindow.CenterOnOwner(this);
        ItemsList.Focus();
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e)
        => UpdateCommands();

    private void UpdateCommands()
    {
        var hasSelection = ItemsList.SelectedItem != null;
        EditButton.IsEnabled = hasSelection;
        OpenButton.IsEnabled = hasSelection;
        RemoveButton.IsEnabled = hasSelection;
    }

    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        var path = PickPath();
        if (path == null) return;
        if (ContainsPath(path))
        {
            AppMessageWindow.Show(this, DuplicateMessage, Title);
            return;
        }

        _items.Add(path);
        ItemsList.SelectedItem = path;
        UpdateCommands();
    }

    private void OnEditClick(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is not string current) return;

        var path = PickPath(current);
        if (path == null) return;
        if (!path.Equals(current, StringComparison.OrdinalIgnoreCase) && ContainsPath(path))
        {
            AppMessageWindow.Show(this, DuplicateMessage, Title);
            return;
        }

        var index = _items.IndexOf(current);
        if (index < 0) return;
        _items[index] = path;
        ItemsList.SelectedItem = path;
    }

    private void OnOpenClick(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is string path)
            ShellReveal.OpenPath(this, path);
    }

    private void OnRemoveClick(object sender, RoutedEventArgs e)
        => RemoveSelected();

    private void OnListPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Insert)
        {
            OnAddClick(sender, e);
            e.Handled = true;
        }
        else if (e.Key == Key.Delete && RemoveButton.IsEnabled)
        {
            RemoveSelected();
            e.Handled = true;
        }
        else if (e.Key == Key.F2 && EditButton.IsEnabled)
        {
            OnEditClick(sender, e);
            e.Handled = true;
        }
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
        => Close();

    private void RemoveSelected()
    {
        if (ItemsList.SelectedItem is not string selected) return;
        var index = _items.IndexOf(selected);
        if (index < 0) return;
        _items.RemoveAt(index);
        if (_items.Count > 0)
            ItemsList.SelectedIndex = Math.Min(index, _items.Count - 1);
        UpdateCommands();
    }

    private string? PickPath(string? initial = null)
        => _kind == SettingsPathListKind.TemplateFolders
            ? PickFolder(initial)
            : PickV8iFile(initial);

    private string? PickFolder(string? initial)
    {
        var dlg = new OpenFolderDialog { Title = Title };
        if (!string.IsNullOrWhiteSpace(initial) && Directory.Exists(initial))
            dlg.InitialDirectory = initial;
        return dlg.ShowDialog(this) == true ? dlg.FolderName : null;
    }

    private string? PickV8iFile(string? initial)
    {
        var dlg = new OpenFileDialog
        {
            Title = Title,
            Filter = "Списки информационных баз (*.v8i)|*.v8i|Все файлы (*.*)|*.*",
            CheckFileExists = true
        };

        if (!string.IsNullOrWhiteSpace(initial))
        {
            try
            {
                var dir = Path.GetDirectoryName(initial);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                    dlg.InitialDirectory = dir;
                dlg.FileName = Path.GetFileName(initial);
            }
            catch
            {
                // Ignore bad initial path.
            }
        }

        return dlg.ShowDialog(this) == true ? dlg.FileName : null;
    }

    private bool ContainsPath(string path)
        => _items.Any(x => x.Equals(path, StringComparison.OrdinalIgnoreCase));

    private string DuplicateMessage
        => _kind == SettingsPathListKind.TemplateFolders
            ? "Такой каталог уже есть в списке."
            : "Такой файл уже есть в списке.";
}
