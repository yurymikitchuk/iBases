using System.Windows;
using IBases.Services;

namespace IBases;

public partial class FollowLinkWindow : Window
{
    public string Link { get; private set; } = "";

    public FollowLinkWindow()
    {
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);
    }

    public static string? Prompt(Window owner)
    {
        var dlg = new FollowLinkWindow { Owner = owner };
        // Prefill before first layout so height/center stay stable (no post-show resize).
        dlg.TryPrefillFromClipboard();
        return dlg.ShowDialog() == true ? dlg.Link : null;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        LinkBox.Focus();
        LinkBox.SelectAll();
    }

    private void TryPrefillFromClipboard()
    {
        try
        {
            if (!Clipboard.ContainsText()) return;
            var text = Clipboard.GetText();
            if (!NavigationLink.LooksLikeNavigationLink(text)) return;
            LinkBox.Text = text.Trim();
        }
        catch
        {
            // Clipboard may be locked by another process.
        }
    }

    private void OnGoClick(object sender, RoutedEventArgs e)
    {
        if (!NavigationLink.TryNormalize(LinkBox.Text, out var link, out var error))
        {
            AppMessageWindow.Show(this, error ?? "Некорректная ссылка.", Title);
            LinkBox.Focus();
            LinkBox.SelectAll();
            return;
        }

        Link = link;
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
