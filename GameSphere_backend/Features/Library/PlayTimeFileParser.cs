using System.Globalization;
using System.Text;
using System.Text.Json;

namespace GameSphere_backend.Features.Library;

public sealed record PlayTimeRow(string Title, int Minutes);

/// <summary>
/// Reads a file with one game and its hours in each row. Accepts CSV with a header, a JSON list
/// of objects or a JSON object of title and hours. Any invalid row refuses the whole file.
/// </summary>
public static class PlayTimeFileParser
{
    private const int MaxRows = 5000;
    private const int MaxJsonDepth = 4;
    private static readonly string[] TitleNames = ["game", "jogo", "title"];
    private static readonly string[] HoursNames = ["hours", "horas"];
    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <returns>The rows, or null when the content is not usable.</returns>
    public static IReadOnlyList<PlayTimeRow>? Parse(byte[] content, bool isJson)
    {
        try
        {
            var text = StrictUtf8.GetString(content).TrimStart('\uFEFF');
            var rows = isJson ? ReadJson(text) : ReadCsv(text);
            return IsUsable(rows) ? rows : null;
        }
        catch (Exception exception) when (exception is FormatException or JsonException or DecoderFallbackException)
        {
            return null;
        }
    }

    private static bool IsUsable(List<PlayTimeRow> rows) =>
        rows.Count is > 0 and <= MaxRows
        && rows.Select(row => row.Title).Distinct(StringComparer.OrdinalIgnoreCase).Count() == rows.Count;

    private static List<PlayTimeRow> ReadJson(string text)
    {
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = MaxJsonDepth });
        return document.RootElement.ValueKind switch
        {
            JsonValueKind.Array => document.RootElement.EnumerateArray().Select(ReadJsonRow).ToList(),
            JsonValueKind.Object => document.RootElement.EnumerateObject()
                .Select(property => CreateRow(property.Name, ReadJsonHours(property.Value))).ToList(),
            _ => throw new FormatException("The JSON has no list of games."),
        };
    }

    private static PlayTimeRow ReadJsonRow(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object
            || FindProperty(element, TitleNames) is not { ValueKind: JsonValueKind.String } title
            || FindProperty(element, HoursNames) is not { } hours)
        {
            throw new FormatException("A row has no title or hours.");
        }

        return CreateRow(title.GetString()!, ReadJsonHours(hours));
    }

    private static JsonElement? FindProperty(JsonElement element, string[] names)
    {
        foreach (var name in names)
        {
            if (element.TryGetProperty(name, out var value))
            {
                return value;
            }
        }

        return null;
    }

    private static decimal ReadJsonHours(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDecimal(out var hours)
            ? hours
            : throw new FormatException("The hours are not a number.");

    private static List<PlayTimeRow> ReadCsv(string text)
    {
        var lines = text.Split('\n').Select(line => line.Trim('\r', ' ')).Where(line => line.Length > 0).ToList();
        if (lines.Count is 0 or > MaxRows + 1)
        {
            throw new FormatException("The file has no rows or has too many.");
        }

        var separator = lines[0].Contains(';') ? ';' : ',';
        var header = SplitLine(lines[0], separator);
        var titleColumn = FindColumn(header, TitleNames);
        var hoursColumn = FindColumn(header, HoursNames);

        return lines.Skip(1).Select(line =>
        {
            var cells = SplitLine(line, separator);
            return cells.Count == header.Count
                ? CreateRow(cells[titleColumn], ParseHours(cells[hoursColumn]))
                : throw new FormatException("A row has a different number of columns.");
        }).ToList();
    }

    private static int FindColumn(List<string> header, string[] names)
    {
        var column = header.FindIndex(cell => names.Contains(cell.Trim(), StringComparer.OrdinalIgnoreCase));
        return column >= 0 ? column : throw new FormatException("The header has no title or hours column.");
    }

    private static List<string> SplitLine(string line, char separator)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var index = 0; index < line.Length; index++)
        {
            var character = line[index];
            if (character == '"' && quoted && index + 1 < line.Length && line[index + 1] == '"')
            {
                cell.Append('"');
                index++;
            }
            else if (character == '"')
            {
                quoted = !quoted;
            }
            else if (character == separator && !quoted)
            {
                cells.Add(cell.ToString());
                cell.Clear();
            }
            else
            {
                cell.Append(character);
            }
        }

        cells.Add(cell.ToString());
        return quoted ? throw new FormatException("A quote is not closed.") : cells;
    }

    private static decimal ParseHours(string text) =>
        decimal.Parse(text.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);

    private static PlayTimeRow CreateRow(string title, decimal hours)
    {
        if (string.IsNullOrWhiteSpace(title) || hours < 0 || hours > PlayTimeRecord.MaxMinutes / 60)
        {
            throw new FormatException("A row has no title or its hours are out of range.");
        }

        return new PlayTimeRow(title.Trim(), (int)Math.Round(hours * 60, MidpointRounding.AwayFromZero));
    }
}
