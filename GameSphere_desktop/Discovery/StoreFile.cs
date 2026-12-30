using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace GameSphere_desktop.Discovery;

/// <summary>Reads the small files stores leave behind, with limits on size and depth.</summary>
internal static partial class StoreFile
{
    public const int MaxBytes = 16 * 1024 * 1024;
    public const int MaxDepth = 64;

    public static FileStream Open(string path, long maxBytes)
    {
        // Checked before opening: a named pipe also has no length, and opening one would wait forever.
        if (new FileInfo(path).Length == 0)
        {
            throw new InvalidDataException("Empty file.");
        }

        var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        if (stream.Length <= maxBytes)
        {
            return stream;
        }

        stream.Dispose();
        throw new InvalidDataException("File too large.");
    }

    public static byte[] ReadBytes(string path)
    {
        using var stream = Open(path, MaxBytes);
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    public static string ReadText(string path)
    {
        using var reader = new StreamReader(new MemoryStream(ReadBytes(path)), Encoding.UTF8);
        return reader.ReadToEnd();
    }

    public static JsonElement ReadJson(string path)
    {
        using var document = JsonDocument.Parse(WithoutHalfCharacters(ReadText(path)), new JsonDocumentOptions
        {
            MaxDepth = MaxDepth,
            AllowTrailingCommas = true,
            CommentHandling = JsonCommentHandling.Skip,
        });
        return document.RootElement.Clone();
    }

    /// <summary>
    /// JSON can have half of a character written as an escape, and then reading that value, or even looking for another one
    /// next to it, fails. It becomes U+FFFD, as broken bytes already do, so only that value is wrong.
    /// </summary>
    internal static string WithoutHalfCharacters(string json)
        => json.Contains(@"\ud", StringComparison.OrdinalIgnoreCase)
            ? JsonEscape().Replace(json, escape => escape.Groups["half"].Success ? @"\ufffd" : escape.Value)
            : json;

    // Every escape is matched, so that the second slash of an escaped one is never taken for the start of another.
    [GeneratedRegex(@"\\(?:u[dD][89abAB][0-9a-fA-F]{2}\\u[dD][c-fC-F][0-9a-fA-F]{2}|(?<half>u[dD][89a-fA-F][0-9a-fA-F]{2})|.)")]
    private static partial Regex JsonEscape();

    public static XDocument ReadXml(string path)
    {
        var bytes = ReadBytes(path);
        using (var reader = OpenXml(bytes))
        {
            while (reader.Read())
            {
                if (reader.Depth > MaxDepth)
                {
                    throw new InvalidDataException("XML too deep.");
                }
            }
        }

        using var again = OpenXml(bytes);
        return XDocument.Load(again);
    }

    private static XmlReader OpenXml(byte[] bytes) => XmlReader.Create(new MemoryStream(bytes), new XmlReaderSettings
    {
        DtdProcessing = DtdProcessing.Prohibit,
        XmlResolver = null,
    });
}
