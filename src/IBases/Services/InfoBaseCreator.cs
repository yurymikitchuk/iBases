using System.Diagnostics;
using System.IO;
using System.Text;
using IBases.Models;

namespace IBases.Services;

/// <summary>
/// Creates an empty file infobase via thick client CREATEINFOBASE (stock-compatible).
/// </summary>
public static class InfoBaseCreator
{
    public static (bool Ok, string? Error) CreateEmptyFile(
        string directory,
        UiPrefs prefs,
        StartCfg? cfg = null)
        => CreateFile(directory, templateSourcePath: null, prefs, cfg, timeoutMs: 120_000);

    /// <summary>
    /// CREATEINFOBASE File="…" /UseTemplate "path\to\1cv8.cf|.dt"
    /// </summary>
    public static (bool Ok, string? Error) CreateFromTemplate(
        string directory,
        string templateSourcePath,
        UiPrefs prefs,
        StartCfg? cfg = null)
    {
        var template = (templateSourcePath ?? "").Trim();
        if (string.IsNullOrWhiteSpace(template) || !File.Exists(template))
            return (false, "Файл шаблона не найден.");

        var ext = Path.GetExtension(template);
        if (!ext.Equals(".cf", StringComparison.OrdinalIgnoreCase)
            && !ext.Equals(".dt", StringComparison.OrdinalIgnoreCase))
            return (false, "Шаблон должен быть файлом .cf или .dt.");

        // .dt demos can be large — allow up to 15 minutes.
        return CreateFile(directory, template, prefs, cfg, timeoutMs: 900_000);
    }

    private static (bool Ok, string? Error) CreateFile(
        string directory,
        string? templateSourcePath,
        UiPrefs prefs,
        StartCfg? cfg,
        int timeoutMs)
    {
        var dir = (directory ?? "").Trim().TrimEnd('\\', '/');
        if (string.IsNullOrWhiteSpace(dir))
            return (false, "Укажите каталог информационной базы.");

        try
        {
            if (Directory.Exists(dir))
            {
                if (Directory.EnumerateFileSystemEntries(dir).Any())
                    return (false, "Каталог не пуст. Укажите новый или пустой каталог.");
            }
            else
            {
                Directory.CreateDirectory(dir);
            }
        }
        catch (Exception ex)
        {
            return (false, "Не удалось подготовить каталог:\n" + ex.Message);
        }

        var platform = PlatformLocator.FindBest("8.3", AppArch.Unspecified, prefs, cfg)
                       ?? PlatformLocator.FindBest("", AppArch.Unspecified, prefs, cfg);
        if (platform == null || !File.Exists(platform.ThickExePath))
            return (false, "Не найден толстый клиент 1С (1cv8.exe) для CREATEINFOBASE.");

        var args = "CREATEINFOBASE File=" + Quote(dir);
        if (!string.IsNullOrWhiteSpace(templateSourcePath))
            args += " /UseTemplate " + Quote(templateSourcePath);

        try
        {
            using var process = Process.Start(new ProcessStartInfo
            {
                FileName = platform.ThickExePath,
                Arguments = args,
                UseShellExecute = false,
                CreateNoWindow = true,
                WorkingDirectory = Path.GetDirectoryName(platform.ThickExePath) ?? "",
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });

            if (process == null)
                return (false, "Не удалось запустить CREATEINFOBASE.");

            if (!process.WaitForExit(timeoutMs))
            {
                try { process.Kill(entireProcessTree: true); } catch { /* ignore */ }
                return (false, "Создание информационной базы превысило время ожидания.");
            }

            if (process.ExitCode != 0)
            {
                var detail = ReadProcessOutput(process);
                return (false,
                    "CREATEINFOBASE завершился с кодом " + process.ExitCode
                    + (string.IsNullOrWhiteSpace(detail) ? "" : ":\n" + detail));
            }

            // Stock leaves 1Cv8.1CD (and related) in the folder.
            if (!Directory.EnumerateFiles(dir).Any())
                return (false, "Каталог после CREATEINFOBASE пуст — база не создана.");

            PlatformLocator.Remember(prefs, platform);
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, "Ошибка CREATEINFOBASE:\n" + ex.Message);
        }
    }

    private static string Quote(string value)
    {
        var escaped = value.Replace("\"", "\"\"", StringComparison.Ordinal);
        return "\"" + escaped + "\"";
    }

    private static string ReadProcessOutput(Process process)
    {
        try
        {
            var sb = new StringBuilder();
            var stdout = process.StandardOutput.ReadToEnd();
            var stderr = process.StandardError.ReadToEnd();
            if (!string.IsNullOrWhiteSpace(stdout)) sb.Append(stdout.Trim());
            if (!string.IsNullOrWhiteSpace(stderr))
            {
                if (sb.Length > 0) sb.AppendLine();
                sb.Append(stderr.Trim());
            }
            return sb.ToString();
        }
        catch
        {
            return "";
        }
    }
}
