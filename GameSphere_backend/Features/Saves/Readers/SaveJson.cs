using System.Text.Json;

namespace GameSphere_backend.Features.Saves.Readers;

/// <summary>Safe access to the JSON of a save, where any value can be missing or have the wrong type.</summary>
internal static class SaveJson
{
    private const int MaxDepth = 64;
    private const long MaxValue = 1_000_000_000_000;

    /// <returns>The document, or null when the content is not a JSON object.</returns>
    public static JsonDocument? ParseObject(ReadOnlyMemory<byte> content)
    {
        if (content.Span.StartsWith("\uFEFF"u8))
        {
            content = content[3..];
        }

        try
        {
            var document = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = MaxDepth });
            if (document.RootElement.ValueKind == JsonValueKind.Object)
            {
                return document;
            }

            document.Dispose();
            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static JsonElement? Object(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Object ? value : null;

    /// <returns>The value rounded down, or null when it is missing or impossible.</returns>
    public static long? Counter(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) ? Counter(value) : null;

    public static long? Counter(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number) && number is >= 0 and <= MaxValue
            ? (long)number
            : null;

    /// <summary>For formats that only write a counter after it starts: missing means zero.</summary>
    public static long? CounterOrZero(JsonElement parent, string name) =>
        parent.TryGetProperty(name, out var value) ? Counter(value) : 0;

    /// <returns>The sum, or null when a value or the sum is impossible.</returns>
    public static long? Sum(IEnumerable<long?> values)
    {
        long total = 0;
        foreach (var value in values)
        {
            total += value ?? MaxValue + 1;
            if (total > MaxValue)
            {
                return null;
            }
        }

        return total;
    }

    /// <summary>Keeps only the metrics that could be read.</summary>
    public static IReadOnlyDictionary<string, long> Metrics(params (string Key, long? Value)[] metrics) =>
        metrics.Where(metric => metric.Value is not null).ToDictionary(metric => metric.Key, metric => metric.Value!.Value);
}
