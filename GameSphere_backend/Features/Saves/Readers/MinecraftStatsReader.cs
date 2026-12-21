using System.Text.Json;

namespace GameSphere_backend.Features.Saves.Readers;

/// <summary>Reads the statistics of one world (<c>stats/*.json</c>) from Minecraft Java 1.13 or later.</summary>
public sealed class MinecraftStatsReader : ISaveReader
{
    private const int CentimetresPerKilometre = 100_000;
    private const int CentimetresPerMetre = 100;
    private const int DamagePerHeart = 20;
    private const int TicksPerHour = 20 * 60 * 60;

    public string GameId => "minecraft";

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
        return new SaveReading(GameId, "Minecraft", SaveJson.Metrics(
            (SaveMetricKeys.Mined, Total(stats, "minecraft:mined")),
            (SaveMetricKeys.BlockKinds, Kinds(stats, "minecraft:mined")),
            (SaveMetricKeys.Diamonds, SaveJson.Sum([One(stats, "minecraft:mined", "diamond_ore"), One(stats, "minecraft:mined", "deepslate_diamond_ore")])),
            (SaveMetricKeys.Debris, One(stats, "minecraft:mined", "ancient_debris")),
            (SaveMetricKeys.Crafted, Total(stats, "minecraft:crafted")),
            (SaveMetricKeys.CraftedKinds, Kinds(stats, "minecraft:crafted")),
            (SaveMetricKeys.PickedUp, Total(stats, "minecraft:picked_up")),
            (SaveMetricKeys.ToolsBroken, Total(stats, "minecraft:broken")),
            (SaveMetricKeys.MobKinds, Kinds(stats, "minecraft:killed")),
            (SaveMetricKeys.Dragons, One(stats, "minecraft:killed", "ender_dragon")),
            (SaveMetricKeys.Withers, One(stats, "minecraft:killed", "wither")),
            (SaveMetricKeys.Walked, walked / CentimetresPerKilometre),
            (SaveMetricKeys.Mobs, SaveJson.CounterOrZero(custom, "minecraft:mob_kills")),
            (SaveMetricKeys.Jumps, SaveJson.CounterOrZero(custom, "minecraft:jump")),
            (SaveMetricKeys.Deaths, SaveJson.CounterOrZero(custom, "minecraft:deaths")),
            (SaveMetricKeys.Swum, SaveJson.CounterOrZero(custom, "minecraft:swim_one_cm") / CentimetresPerKilometre),
            (SaveMetricKeys.Sailed, SaveJson.CounterOrZero(custom, "minecraft:boat_one_cm") / CentimetresPerKilometre),
            (SaveMetricKeys.Ridden, SaveJson.CounterOrZero(custom, "minecraft:horse_one_cm") / CentimetresPerKilometre),
            (SaveMetricKeys.Glided, SaveJson.CounterOrZero(custom, "minecraft:aviate_one_cm") / CentimetresPerKilometre),
            (SaveMetricKeys.Climbed, SaveJson.CounterOrZero(custom, "minecraft:climb_one_cm") / CentimetresPerMetre),
            (SaveMetricKeys.Damage, SaveJson.CounterOrZero(custom, "minecraft:damage_dealt") / DamagePerHeart),
            (SaveMetricKeys.Sleeps, SaveJson.CounterOrZero(custom, "minecraft:sleep_in_bed")),
            (SaveMetricKeys.Trades, SaveJson.CounterOrZero(custom, "minecraft:traded_with_villager")),
            (SaveMetricKeys.Bred, SaveJson.CounterOrZero(custom, "minecraft:animals_bred")),
            (SaveMetricKeys.Fished, SaveJson.CounterOrZero(custom, "minecraft:fish_caught")),
            (SaveMetricKeys.Chests, SaveJson.CounterOrZero(custom, "minecraft:open_chest")),
            (SaveMetricKeys.Enchanted, SaveJson.CounterOrZero(custom, "minecraft:enchant_item")),
            (SaveMetricKeys.Raids, SaveJson.CounterOrZero(custom, "minecraft:raid_win")),
            (SaveMetricKeys.PlayTime, playTime / TicksPerHour)));
    }

    private static long? One(JsonElement stats, string group, string name) =>
        SaveJson.Object(stats, group) is { } values ? SaveJson.CounterOrZero(values, $"minecraft:{name}") : 0;

    private static long Kinds(JsonElement stats, string group) =>
        SaveJson.Object(stats, group)?.EnumerateObject().Count(value => SaveJson.Counter(value.Value) > 0) ?? 0;

    private static long? Total(JsonElement stats, string group) =>
        SaveJson.Object(stats, group) is { } values ? SaveJson.Sum(values.EnumerateObject().Select(value => SaveJson.Counter(value.Value))) : 0;
}
