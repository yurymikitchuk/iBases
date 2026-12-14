using System.IO;
using System.Text;

namespace IBases.V8i;

public static class V8iParser
{
    private static readonly UTF8Encoding Utf8WithBom = new(encoderShouldEmitUTF8Identifier: true);
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly UTF8Encoding Utf8Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static V8iDocument ParseFile(string path)
    {
        var bytes = File.ReadAllBytes(path);
        var encoding = DetectEncoding(bytes);
        return Parse(Decode(bytes, encoding));
    }

    /// <summary>Decode file bytes with <paramref name="encoding"/>, stripping a matching BOM.</summary>
    public static string Decode(byte[] bytes, Encoding encoding)
    {
        var preamble = encoding.GetPreamble();
        if (preamble.Length > 0
            && bytes.Length >= preamble.Length
            && bytes.AsSpan(0, preamble.Length).SequenceEqual(preamble))
            return encoding.GetString(bytes, preamble.Length, bytes.Length - preamble.Length);
        return encoding.GetString(bytes);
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

    /// <summary>
    /// Detects ibases.v8i encoding from BOM (Workspace1C #277). No BOM:
    /// valid UTF-8 with non-ASCII → UTF-8 without BOM; otherwise ANSI
    /// (<see cref="Encoding.Default"/>, typically cp1251 on Russian Windows).
    /// Missing file → UTF-8 with BOM (stock native for new lists).
    /// </summary>
    public static Encoding DetectEncoding(string filePath)
    {
        if (!File.Exists(filePath))
            return Utf8WithBom;

        var bytes = File.ReadAllBytes(filePath);
        return DetectEncoding(bytes);
    }

    /// <summary>Same rules as <see cref="DetectEncoding(string)"/> for an already-read buffer.</summary>
    public static Encoding DetectEncoding(byte[] bytes)
    {
        if (bytes.Length >= 4
            && bytes[0] == 0xFF && bytes[1] == 0xFE && bytes[2] == 0x00 && bytes[3] == 0x00)
            return new UTF32Encoding(bigEndian: false, byteOrderMark: true);
        if (bytes.Length >= 4
            && bytes[0] == 0x00 && bytes[1] == 0x00 && bytes[2] == 0xFE && bytes[3] == 0xFF)
            return new UTF32Encoding(bigEndian: true, byteOrderMark: true);
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF)
            return Utf8WithBom;
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE)
            return new UnicodeEncoding(bigEndian: false, byteOrderMark: true);
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF)
            return new UnicodeEncoding(bigEndian: true, byteOrderMark: true);

        // Editors often save UTF-8 without BOM; cp1251 Cyrillic is rarely valid UTF-8.
        if (IsUtf8NoBomCandidate(bytes))
            return Utf8NoBom;

        return Encoding.Default;
    }

    /// <summary>
    /// True when bytes are strict UTF-8 and contain at least one multi-byte sequence.
    /// ASCII-only stays ANSI so stock lists without BOM keep <see cref="Encoding.Default"/>.
    /// </summary>
    internal static bool IsUtf8NoBomCandidate(byte[] bytes)
    {
        if (bytes.Length == 0)
            return false;

        try
        {
            Utf8Strict.GetCharCount(bytes);
        }
        catch (DecoderFallbackException)
        {
            return false;
        }

        foreach (var b in bytes)
        {
            if (b >= 0x80)
                return true;
        }

        return false;
    }
}
