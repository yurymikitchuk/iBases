using System.Windows;
using System.Windows.Input;
using IBases.Services;

namespace IBases;

public partial class IconPickerWindow : Window
{
    /// <summary>Selected catalog key; null/empty means stock Database.png.</summary>
    public string? SelectedKey { get; private set; }

    public IconPickerWindow(string? currentKey)
    {
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);

        var items = new List<IbIconCatalog.Entry>
        {
            new("", "По умолчанию", IbIconCatalog.DefaultPackUri)
        };
        items.AddRange(IbIconCatalog.Pack);
        IconList.ItemsSource = items;

        var want = IbIconCatalog.CanonicalKey(currentKey) ?? "";
        IconList.SelectedItem = items.FirstOrDefault(e =>
            e.Key.Equals(want, StringComparison.OrdinalIgnoreCase));
        if (IconList.SelectedItem == null)
            IconList.SelectedIndex = 0;
    }

    /// <summary>
    /// Returns chosen key (null = default / clear). Cancel → keep previous (returns false).
    /// </summary>
    public static bool TryPick(Window owner, string? currentKey, out string? selectedKey)
    {
        var dlg = new IconPickerWindow(currentKey) { Owner = owner };
        if (dlg.ShowDialog() == true)
        {
            selectedKey = string.IsNullOrWhiteSpace(dlg.SelectedKey) ? null : dlg.SelectedKey;
            return true;
        }

        selectedKey = currentKey;
        return false;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        DialogWindow.CenterOnOwner(this);
        IconList.Focus();
    }

    private void OnListDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (IconList.SelectedItem != null)
            Accept();
    }

    private void OnOkClick(object sender, RoutedEventArgs e) => Accept();

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Accept()
    {
        if (IconList.SelectedItem is IbIconCatalog.Entry entry)
            SelectedKey = string.IsNullOrEmpty(entry.Key) ? null : entry.Key;
        else
            SelectedKey = null;

        DialogResult = true;
        Close();
    }
}
