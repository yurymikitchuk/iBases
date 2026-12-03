using System.Diagnostics;
using System.IO;
using System.Windows;

namespace IBases.Services;

/// <summary>Opens a file or folder path in Windows Explorer.</summary>
public static class ShellReveal
{
    public static void OpenPath(Window owner, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            AppMessageWindow.Show(owner, "Укажите путь.", owner.Title);
            return;
        }

        string full;
        try
        {
            full = Path.GetFullPath(path.Trim());
        }
        catch
        {
            AppMessageWindow.Show(owner, "Путь не найден.", owner.Title);
            return;
        }

        string args;
        if (Directory.Exists(full))
        {
            args = Quote(full);
        }
        else if (File.Exists(full))
        {
            args = "/select," + Quote(full);
        }
        else
        {
            AppMessageWindow.Show(owner, "Путь не найден.", owner.Title);
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "explorer.exe",
                Arguments = args,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            AppMessageWindow.Show(owner, "Не удалось открыть проводник:\n" + ex.Message, owner.Title);
        }
    }

    private static string Quote(string path) => "\"" + path + "\"";
}
