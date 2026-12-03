using System.Windows;
using IBases.Models;
using IBases.Services;

namespace IBases;

public partial class LaunchWithParamsWindow : Window
{
    public string OneShotParameters { get; private set; } = "";

    public LaunchWithParamsWindow(BaseNode node)
    {
        InitializeComponent();
        DialogWindow.SuppressStartupFlash(this);
        Title = "Запуск с параметрами — " + node.Title;
        TitleText.Text = node.Title;
        ConnectText.Text = string.IsNullOrWhiteSpace(node.ConnectString)
            ? "не указано"
            : node.ConnectString.Trim();
    }

    /// <summary>Returns one-shot command-line fragment, or null if cancelled.</summary>
    public static string? Prompt(Window owner, BaseNode node)
    {
        var dlg = new LaunchWithParamsWindow(node) { Owner = owner };
        return dlg.ShowDialog() == true ? dlg.OneShotParameters : null;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        DialogWindow.CenterOnOwner(this);
        ParamsBox.Focus();
    }

    private void OnLaunchClick(object sender, RoutedEventArgs e)
    {
        OneShotParameters = (ParamsBox.Text ?? "").Trim();
        DialogResult = true;
        Close();
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
