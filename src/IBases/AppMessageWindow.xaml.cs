using System.Windows;

namespace IBases;

public partial class AppMessageWindow : Window
{
    public AppMessageWindow(string message, string? title = null)
    {
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);
        if (!string.IsNullOrWhiteSpace(title))
            Title = title;
        MessageText.Text = message;
        Loaded += (_, _) => OkButton.Focus();
    }

    public static void Show(Window owner, string message, string? title = null)
    {
        var dlg = new AppMessageWindow(message, title) { Owner = owner };
        dlg.ShowDialog();
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
