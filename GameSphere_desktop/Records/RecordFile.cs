using System.Globalization;
using System.Text;
using System.Text.Json;
using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Records;

/// <summary>One achievement that the record of a game says was earned.</summary>
public sealed record RecordedAchievement(string Name, DateTimeOffset? UnlockedAt);

/// <summary>
/// Reads the record of achievements that a game keeps: an INI with one section for each, or a JSON with one object for
/// each. It only reads, and only what clearly says that it was earned counts.
/// </summary>
public static class RecordFile
{
    private const int MaxBytes = 1024 * 1024;
    private const int MaxName = 128;
    // The latest time that a date holds.
    private const long LastSecond = 253_402_300_799;

    /// <returns>Null when the file is strange, cut, too big or held by another program: it is read again another time.</returns>
    public static IReadOnlyList<RecordedAchievement>? Read(string path, IErrorLog log)
    {
        try
        {
            var length = new FileInfo(path).Length;
            // Checked before opening: a named pipe also has no length, and opening one would wait forever.
            if (length is 0 or > MaxBytes)
            {
                throw new InvalidDataException("Empty or too large.");
            }

            byte[] bytes;
            // Not shared with who writes, so that a file that the game holds is left for later.
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > MaxBytes)
                {
                    throw new InvalidDataException("Empty or too large.");
                }

                bytes = new byte[stream.Length];
                stream.ReadExactly(bytes);
            }

            var text = Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF');
            // A name with half a character cannot be read as text.
            return path.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? Json(StoreFile.WithoutHalfCharacters(text)) : Ini(text);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or JsonException or InvalidOperationException)
        {
            // Only the kind, because the message can have the path.
            log.Write("Records.File", new InvalidDataException(error.GetType().Name));
            return null;
        }
    }

    private static List<RecordedAchievement> Json(string text)
    {
        using var document = JsonDocument.Parse(text);
        if (document.RootElement.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidDataException("Not a record.");
        }

        RefuseRepeated(document.RootElement);
        var found = new Dictionary<string, RecordedAchievement>(StringComparer.Ordinal);
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Object)
            {
                RefuseRepeated(property.Value);
            }

            if (IsName(property.Name) && property.Value.ValueKind == JsonValueKind.Object
                && property.Value.TryGetProperty("earned", out var earned) && earned.ValueKind == JsonValueKind.True)
            {
                var seconds = property.Value.TryGetProperty("earned_time", out var time) && time.ValueKind == JsonValueKind.Number
                    && time.TryGetInt64(out var value) ? value : 0;
                found[property.Name] = new RecordedAchievement(property.Name, Time(seconds));
            }
        }

        return [.. found.Values];
    }

    // The same key twice says two things, and neither is clear.
    private static void RefuseRepeated(JsonElement element)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        if (!element.EnumerateObject().All(property => names.Add(property.Name)))
        {
            throw new InvalidDataException("A key twice.");
        }
    }

    private static List<RecordedAchievement> Ini(string text)
    {
        var sections = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        Dictionary<string, string>? keys = null;
        foreach (var line in text.Split('\n').Select(line => line.Trim()))
        {
            if (line.Length == 0 || line[0] is ';' or '#')
            {
                continue;
            }

            if (line[0] == '[' && line[^1] == ']')
            {
                keys = new(StringComparer.OrdinalIgnoreCase);
                if (!sections.TryAdd(line[1..^1], keys))
                {
                    throw new InvalidDataException("A section twice.");
                }

                continue;
            }

            var equals = line.IndexOf('=');
            if (keys is null || equals < 1)
            {
                throw new InvalidDataException("Not a record.");
            }

            keys[line[..equals].TrimEnd()] = line[(equals + 1)..].TrimStart();
        }

        return
        [
            .. sections.Where(section => IsName(section.Key) && section.Value.GetValueOrDefault("Achieved") == "1")
                .Select(section => new RecordedAchievement(
                    section.Key,
                    long.TryParse(section.Value.GetValueOrDefault("UnlockTime"), NumberStyles.None, CultureInfo.InvariantCulture, out var seconds)
                        ? Time(seconds) : null)),
        ];
    }

    private static bool IsName(string name) => name.Length <= MaxName && !string.IsNullOrWhiteSpace(name) && !name.Contains('\0');

    private static DateTimeOffset? Time(long seconds) =>
        seconds is > 0 and <= LastSecond ? DateTimeOffset.FromUnixTimeSeconds(seconds) : null;
}
