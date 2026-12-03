using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using IBases.Models;

namespace IBases;

public partial class SettingsVersionListWindow : Window
{
    private readonly ObservableCollection<SettingsVersionRow> _items;

    public SettingsVersionListWindow(ObservableCollection<SettingsVersionRow> items)
    {
        _items = items;
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);
        ItemsList.ItemsSource = _items;
        UpdateCommands();
    }

    public static void Show(Window owner, ObservableCollection<SettingsVersionRow> items)
    {
        var dlg = new SettingsVersionListWindow(items) { Owner = owner };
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
        RemoveButton.IsEnabled = hasSelection;
    }

    private void OnAddClick(object sender, RoutedEventArgs e)
    {
        var from = "";
        var to = "";
        var arch = AppArch.Unspecified;
        if (!DefaultVersionEditWindow.TryEdit(this, ref from, ref to, ref arch))
            return;

        var row = new SettingsVersionRow(from, to, arch);
        _items.Add(row);
        ItemsList.SelectedItem = row;
        UpdateCommands();
    }

    private void OnEditClick(object sender, RoutedEventArgs e)
    {
        if (ItemsList.SelectedItem is not SettingsVersionRow row) return;

        var from = row.From;
        var to = row.To;
        var arch = row.Arch;
        if (!DefaultVersionEditWindow.TryEdit(this, ref from, ref to, ref arch))
            return;

        row.From = from;
        row.To = to;
        row.Arch = arch;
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
        if (ItemsList.SelectedItem is not SettingsVersionRow selected) return;
        var index = _items.IndexOf(selected);
        if (index < 0) return;
        _items.RemoveAt(index);
        if (_items.Count > 0)
            ItemsList.SelectedIndex = Math.Min(index, _items.Count - 1);
        UpdateCommands();
    }
}
