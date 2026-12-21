using System.Text.Json;

namespace GameSphere_backend.Features.Saves.Readers;

/// <summary>
/// Last attempt for JSON saves of unknown games: uses only counters with a clear name. A name that
/// appears more than once is ambiguous and is left out, because progress is never guessed.
/// </summary>
public sealed class JsonCounterReader : ISaveReader
{
    private static readonly Dictionary<string, string> KnownNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["deaths"] = SaveMetricKeys.Deaths,
        ["deathCount"] = SaveMetricKeys.Deaths,
        ["totalDeaths"] = SaveMetricKeys.Deaths,
        ["kills"] = SaveMetricKeys.Mobs,
        ["killCount"] = SaveMetricKeys.Mobs,
        ["totalKills"] = SaveMetricKeys.Mobs,
        ["jumps"] = SaveMetricKeys.Jumps,
        ["jumpCount"] = SaveMetricKeys.Jumps,
        ["totalJumps"] = SaveMetricKeys.Jumps,
    };

    public string? GameId => null;

    public SaveReading? Read(ReadOnlyMemory<byte> content)
    {
        using var document = SaveJson.ParseObject(content);
        if (document is null)
        {
            return null;
        }

        var found = new List<(string Key, long? Value)>();
        Collect(document.RootElement, found);
        var metrics = SaveJson.Metrics(found.GroupBy(metric => metric.Key).Where(group => group.Count() == 1).Select(group => group.Single()).ToArray());
        return metrics.Count == 0 ? null : new SaveReading("json", null, metrics);
    }

    // The depth is limited by the parser.
    private static void Collect(JsonElement element, List<(string Key, long? Value)> found)
    {
        if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                Collect(item, found);
            }
        }
        else if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (KnownNames.TryGetValue(property.Name.Replace("_", string.Empty), out var key))
                {
                    found.Add((key, SaveJson.Counter(property.Value)));
                }

                Collect(property.Value, found);
            }
        }
    }
}
