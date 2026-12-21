using System.Text.Json;

namespace GameSphere_backend.Features.Saves.Readers;

/// <summary>Reads the statistics of one world (<c>stats/*.json</c>) from Minecraft Java 1.13 or later.</summary>
public sealed class MinecraftStatsReader : ISaveReader
{
    private const int CentimetresPerKilometre = 100_000;
    private const int TicksPerHour = 20 * 60 * 60;

    public SaveReading? Read(ReadOnlyMemory<byte> content)
    {
        using var document = SaveJson.ParseObject(content);
        if (document is null
            || !document.RootElement.TryGetProperty("DataVersion", out _)
            || SaveJson.Object(document.RootElement, "stats") is not { } stats
            || SaveJson.Object(stats, "minecraft:custom") is not { } custom)
        {
            return null;
        }

        var walked = SaveJson.Sum(new[] { "walk", "sprint", "crouch" }.Select(way => SaveJson.CounterOrZero(custom, $"minecraft:{way}_one_cm")));
        // Renamed in Minecraft 1.17. Both count ticks.
        var playTime = SaveJson.Counter(custom, "minecraft:play_time") ?? SaveJson.CounterOrZero(custom, "minecraft:play_one_minute");
        return new SaveReading("minecraft", "Minecraft", SaveJson.Metrics(
            (SaveMetricKeys.Mined, Total(stats, "minecraft:mined")),
            (SaveMetricKeys.Debris, SaveJson.Object(stats, "minecraft:mined") is { } mined ? SaveJson.CounterOrZero(mined, "minecraft:ancient_debris") : 0),
            (SaveMetricKeys.Crafted, Total(stats, "minecraft:crafted")),
            (SaveMetricKeys.Walked, walked / CentimetresPerKilometre),
            (SaveMetricKeys.Mobs, SaveJson.CounterOrZero(custom, "minecraft:mob_kills")),
            (SaveMetricKeys.Jumps, SaveJson.CounterOrZero(custom, "minecraft:jump")),
            (SaveMetricKeys.Deaths, SaveJson.CounterOrZero(custom, "minecraft:deaths")),
            (SaveMetricKeys.PlayTime, playTime / TicksPerHour)));
    }

    private static long? Total(JsonElement stats, string group) =>
        SaveJson.Object(stats, group) is { } values ? SaveJson.Sum(values.EnumerateObject().Select(value => SaveJson.Counter(value.Value))) : 0;
}
