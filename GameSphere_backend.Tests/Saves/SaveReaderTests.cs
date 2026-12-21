#nullable enable

using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using GameSphere_backend.Features.Saves.Readers;
using Xunit;

namespace GameSphere_backend.Tests.Saves;

public sealed class SaveReaderTests
{
    private static readonly SaveReaderCatalog Catalog = new([new DaveTheDiverReader(), new MinecraftStatsReader(), new JsonCounterReader()]);

    [Fact]
    public void Dave_the_diver_save_gives_only_the_counters_it_proves()
    {
        var reading = Catalog.Read(SaveSamples.DaveTheDiver)!;

        Assert.Equal("dave-the-diver", reading.ReaderId);
        Assert.Equal("Dave the Diver", reading.GameTitle);
        AssertMetrics(reading, new()
        {
            ["fish"] = 17, ["species"] = 2, ["depth"] = 236, ["haul"] = 31, ["missions"] = 2,
            ["recipes"] = 7, ["recipeUpgrades"] = 20, ["photos"] = 4,
            ["harpoon"] = 9, ["weaponHunts"] = 0, ["melee"] = 0, ["weapons"] = 3, ["collected"] = 6,
        });
    }

    [Fact]
    public void Dave_the_diver_new_game_starts_at_zero_and_leaves_out_what_is_missing()
    {
        var reading = Catalog.Read(SaveSamples.Dave("""{"PlayerInfo":{},"AchieveUserData":{"AchieveKeyToCount":{}}}"""))!;

        AssertMetrics(reading, new() { ["fish"] = 0, ["missions"] = 0, ["recipes"] = 0, ["recipeUpgrades"] = 0, ["photos"] = 0,
            ["harpoon"] = 0, ["weaponHunts"] = 0, ["melee"] = 0, ["weapons"] = 0, ["collected"] = 0 });
    }

    [Fact]
    public void Minecraft_statistics_are_converted_to_the_units_shown()
    {
        var reading = Catalog.Read(SaveSamples.Minecraft)!;

        Assert.Equal("minecraft", reading.ReaderId);
        Assert.Equal("Minecraft", reading.GameTitle);
        AssertMetrics(reading, new()
        {
            ["mined"] = 1508, ["debris"] = 3, ["crafted"] = 100, ["walked"] = 3, ["mobs"] = 15,
            ["jumps"] = 122, ["deaths"] = 2, ["playtime"] = 2,
            ["blockKinds"] = 4, ["diamonds"] = 5, ["craftedKinds"] = 2, ["mobKinds"] = 2, ["dragons"] = 1, ["withers"] = 0,
            ["pickedUp"] = 70, ["toolsBroken"] = 0, ["swum"] = 4, ["sailed"] = 0, ["ridden"] = 0, ["glided"] = 0, ["climbed"] = 0,
            ["damage"] = 30, ["sleeps"] = 0, ["trades"] = 8, ["bred"] = 0, ["fished"] = 0, ["chests"] = 0, ["enchanted"] = 0, ["raids"] = 0,
        });
    }

    [Fact]
    public void Minecraft_before_1_17_uses_the_old_name_of_the_play_time()
    {
        var reading = Catalog.Read(Encoding.UTF8.GetBytes("""{"stats":{"minecraft:custom":{"minecraft:play_one_minute":72000}},"DataVersion":2586}"""))!;

        Assert.Equal(1, reading.Metrics["playtime"]);
        Assert.Equal(0, reading.Metrics["mined"]);
    }

    [Fact]
    public void Unknown_json_gives_known_counters_without_naming_a_game()
    {
        var reading = Catalog.Read(Encoding.UTF8.GetBytes("""{"player":{"Death_Count":4,"kills":20,"coins":999},"name":"someone"}"""))!;

        Assert.Equal("json", reading.ReaderId);
        Assert.Null(reading.GameTitle);
        AssertMetrics(reading, new() { ["deaths"] = 4, ["mobs"] = 20 });
    }

    [Fact]
    public void Counter_that_appears_more_than_once_is_left_out()
    {
        var reading = Catalog.Read(Encoding.UTF8.GetBytes("""{"slots":[{"deaths":4},{"deaths":9}],"jumps":3}"""))!;

        AssertMetrics(reading, new() { ["jumps"] = 3 });
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a save")]
    [InlineData("{\"cut\":")]
    [InlineData("[]")]
    [InlineData("{\"settings\":{\"volume\":5}}")]
    [InlineData("{\"stats\":[],\"DataVersion\":1}")]
    [InlineData("{\"stats\":{\"minecraft:custom\":7},\"DataVersion\":1}")]
    public void Content_without_known_progress_has_no_reader(string content)
    {
        Assert.Null(Catalog.Read(Encoding.UTF8.GetBytes(content)));
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("1e300")]
    [InlineData("99999999999999999999")]
    [InlineData("\"12\"")]
    [InlineData("null")]
    [InlineData("{}")]
    public void Impossible_values_are_never_used(string value)
    {
        Assert.Null(Catalog.Read(Encoding.UTF8.GetBytes("""{"deaths":VALUE}""".Replace("VALUE", value))));
        var minecraft = Catalog.Read(Encoding.UTF8.GetBytes("""{"stats":{"minecraft:custom":{"minecraft:deaths":VALUE}},"DataVersion":1}""".Replace("VALUE", value)))!;
        Assert.False(minecraft.Metrics.ContainsKey("deaths"));
        var dave = Catalog.Read(SaveSamples.Dave("""{"PlayerInfo":{"m_BestReachDepth":VALUE},"AchieveUserData":{"AchieveKeyToCount":{"KillFish_1":VALUE}}}""".Replace("VALUE", value)))!;
        Assert.False(dave.Metrics.ContainsKey("depth"));
        Assert.False(dave.Metrics.ContainsKey("fish"));
    }

    [Fact]
    public void Sums_that_overflow_are_left_out()
    {
        var reading = Catalog.Read(Encoding.UTF8.GetBytes("""{"stats":{"minecraft:mined":{"a":900000000000,"b":900000000000},"minecraft:custom":{}},"DataVersion":1}"""))!;

        Assert.False(reading.Metrics.ContainsKey("mined"));
    }

    [Fact]
    public void Byte_order_mark_is_accepted()
    {
        Assert.Equal("minecraft", Catalog.Read(new byte[] { 0xEF, 0xBB, 0xBF }.Concat(SaveSamples.Minecraft).ToArray())!.ReaderId);
    }

    [Fact]
    public void Hostile_files_are_refused_quickly()
    {
        var deep = Encoding.UTF8.GetBytes(new string('[', 1_000_000));
        var large = Encoding.UTF8.GetBytes("{\"deaths\":1,\"x\":\"" + new string('a', SaveReaderCatalog.MaxBytes) + "\"}");
        var wide = Encoding.UTF8.GetBytes("{\"x\":[" + string.Join(',', Enumerable.Repeat("0", SaveReaderCatalog.MaxBytes / 2 - 20)) + "]}");
        var clock = Stopwatch.StartNew();

        Assert.Null(Catalog.Read(deep));
        Assert.Null(Catalog.Read(large));
        Assert.Null(Catalog.Read(wide));

        Assert.True(clock.Elapsed.TotalSeconds < 5, $"Took {clock.Elapsed}.");
    }

    private static void AssertMetrics(SaveReading reading, Dictionary<string, long> expected) =>
        Assert.Equal(expected.OrderBy(metric => metric.Key), reading.Metrics.OrderBy(metric => metric.Key));
}
