using System.Windows;

namespace IBases;

public partial class AppConfirmWindow : Window
{
    public AppConfirmWindow(string message, string? title = null)
    {
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);
        if (!string.IsNullOrWhiteSpace(title))
            Title = title;
        MessageText.Text = message;
        Loaded += (_, _) => YesButton.Focus();
    }

    public static bool Confirm(Window owner, string message, string? title = null)
    {
        var dlg = new AppConfirmWindow(message, title) { Owner = owner };
        return dlg.ShowDialog() == true;
    }

    private void OnYesClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void OnNoClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
