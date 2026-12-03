using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Input;

namespace IBases;

public partial class AboutWindow : Window
{
    public const string ReleasesLatestUrl = "https://github.com/yurymikitchuk/iBases/releases/latest";

    public AboutWindow()
    {
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);
        var ver = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
            ?.InformationalVersion
            ?.Split('+')[0]
            ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString(3)
            ?? "?";
        VersionText.Text = "Номер версии: " + ver;
    }

    public static void Show(Window owner)
    {
        var dlg = new AboutWindow { Owner = owner };
        dlg.ShowDialog();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        DialogWindow.CenterOnOwner(this);
        OkButton.Focus();
    }

    private void OnReleasesLinkClick(object sender, MouseButtonEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = ReleasesLatestUrl,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AppMessageWindow.Show(this,
                "Не удалось открыть ссылку:\n" + ex.Message,
                Title);
        }
    }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
