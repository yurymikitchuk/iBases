using System.IO;
using System.Text;

namespace IBases.V8i;

public static class V8iParser
{
    public static V8iDocument ParseFile(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var text = DecodeUtf8(bytes);
        return Parse(text);
    }

    public static V8iDocument Parse(string text)
    {
        var doc = new V8iDocument();
        V8iSection? current = null;

        using var reader = new StringReader(text);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            line = line.TrimEnd('\r');
            if (line.Length == 0)
                continue;

            // Normal "[Name]" or a broken leftover "]" from a truncated header.
            if (line[0] == '[' && line[^1] == ']' && line.Length >= 2)
            {
                current = new V8iSection { Name = line[1..^1] };
                doc.Sections.Add(current);
                continue;
            }

            if (line == "]")
            {
                current = new V8iSection { Name = "" };
                doc.Sections.Add(current);
                continue;
            }

            if (current is null)
                continue;

            var eq = line.IndexOf('=');
            if (eq <= 0)
            {
                // Skip opaque garbage instead of persisting it as "key=" (breaks 1cestart).
                continue;
            }

            var key = line[..eq];
            var value = line[(eq + 1)..];
            current.Entries.Add(new KeyValuePair<string, string>(key, value));
        }

        return doc;
    }

    internal static string DecodeUtf8(byte[] bytes)
    {
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3);
        return Encoding.UTF8.GetString(bytes);
    }
}
