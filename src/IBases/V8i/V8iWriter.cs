using System.IO;
using System.Text;

namespace IBases.V8i;

public static class V8iWriter
{
    public static string WriteToString(V8iDocument document)
    {
        // Stock 1cestart on Windows expects CRLF in ibases.v8i.
        const string nl = "\r\n";
        var sb = new StringBuilder();
        foreach (var section in document.Sections)
        {
            var name = SanitizeSectionName(section.Name);
            sb.Append('[').Append(name).Append(']').Append(nl);
            foreach (var (key, value) in section.Entries)
            {
                if (!IsWritableKey(key))
                    continue;
                sb.Append(key).Append('=').Append(value ?? "").Append(nl);
            }
        }
        return sb.ToString();
    }

    private static string SanitizeSectionName(string? name)
    {
        var n = (name ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        return string.IsNullOrEmpty(n) ? "Группа" : n;
    }

    private static bool IsWritableKey(string? key)
    {
        if (string.IsNullOrEmpty(key)) return false;
        if (key == "]" || key.StartsWith('[')) return false;
        if (key.IndexOfAny(['\r', '\n', '\0', '=']) >= 0) return false;
        return true;
    }

    public static void WriteFile(string path, V8iDocument document)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        // Preserve existing file encoding (BOM / ANSI); new file → UTF-8 BOM. B5.
        var encoding = V8iParser.DetectEncoding(path);
        File.WriteAllText(path, WriteToString(document), encoding);
    }
}

