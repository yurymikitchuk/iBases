using System.Windows;
using System.Windows.Controls;
using IBases.Models;
using IBases.Services;

namespace IBases;

public partial class DefaultVersionEditWindow : Window
{
    public string FromValue { get; private set; } = "";
    public string ToValue { get; private set; } = "";
    public AppArch ArchValue { get; private set; } = AppArch.Unspecified;

    public DefaultVersionEditWindow(string? from = null, string? to = null, AppArch arch = AppArch.Unspecified)
    {
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);

        AddCombo(ArchBox, AppArch.Unspecified, AppArchText.ToDisplay(AppArch.Unspecified));
        AddCombo(ArchBox, AppArch.X86, AppArchText.ToDisplay(AppArch.X86));
        AddCombo(ArchBox, AppArch.X86Preferred, AppArchText.ToDisplay(AppArch.X86Preferred));
        AddCombo(ArchBox, AppArch.X86_64, AppArchText.ToDisplay(AppArch.X86_64));
        AddCombo(ArchBox, AppArch.X86_64Preferred, AppArchText.ToDisplay(AppArch.X86_64Preferred));

        FromBox.Text = from ?? "";
        ToBox.Text = to ?? "";
        SelectTag(ArchBox, arch);
    }

    public static bool TryEdit(
        Window owner,
        ref string from,
        ref string to,
        ref AppArch arch)
    {
        var dlg = new DefaultVersionEditWindow(from, to, arch) { Owner = owner };
        if (dlg.ShowDialog() != true)
            return false;

        from = dlg.FromValue;
        to = dlg.ToValue;
        arch = dlg.ArchValue;
        return true;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        DialogWindow.CenterOnOwner(this);
        FromBox.Focus();
        FromBox.SelectAll();
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        var from = (FromBox.Text ?? "").Trim();
        var to = (ToBox.Text ?? "").Trim();
        if (string.IsNullOrEmpty(from) || string.IsNullOrEmpty(to))
        {
            AppMessageWindow.Show(this,
                "Укажите версию из свойств базы и используемую версию платформы.",
                Title);
            return;
        }

        FromValue = from;
        ToValue = to;
        ArchValue = ArchBox.SelectedItem is ComboBoxItem { Tag: AppArch a } ? a : AppArch.Unspecified;
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private static void AddCombo(ComboBox box, AppArch tag, string text)
        => box.Items.Add(new ComboBoxItem { Content = text, Tag = tag });

    private static void SelectTag(ComboBox box, AppArch tag)
    {
        foreach (ComboBoxItem item in box.Items)
        {
            if (item.Tag is AppArch a && a == tag)
            {
                box.SelectedItem = item;
                return;
            }
        }

        if (box.Items.Count > 0)
            box.SelectedIndex = 0;
    }
}
