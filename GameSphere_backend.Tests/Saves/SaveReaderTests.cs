#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Text.Json;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using Microsoft.Extensions.Options;
using Xunit;

namespace GameSphere_backend.Tests.Saves;

public sealed class SaveReaderTests
{
    private static readonly SaveReaderCatalog Catalog = new([new DaveTheDiverReader(), new MinecraftStatsReader(), new RedDeadRedemption2Reader(Options.Create(new RedDeadRedemption2Options())), new AutomaticReader()]);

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

    // Since 26.1 the file is in players/stats; only its content reaches the server.
    [Fact]
    public void Minecraft_statistics_of_the_new_layout_are_read()
    {
        var reading = Catalog.Read(Encoding.UTF8.GetBytes(
            """{"DataVersion":4790,"stats":{"minecraft:custom":{"minecraft:play_time":144000,"minecraft:jump":9},"minecraft:mined":{"minecraft:stone":3}}}"""))!;

        Assert.Equal("minecraft", reading.ReaderId);
        Assert.Equal(2, reading.Metrics["playtime"]);
        Assert.Equal(9, reading.Metrics["jumps"]);
        Assert.Equal(3, reading.Metrics["mined"]);
    }

    [Fact]
    public void Unknown_json_gives_known_counters_without_naming_a_game()
    {
        var reading = Catalog.Read(Encoding.UTF8.GetBytes("""{"player":{"Death_Count":4,"kills":20,"coins":999},"name":"someone"}"""))!;

        Assert.Equal("auto", reading.ReaderId);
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
    public void Number_between_quotes_counts_only_for_the_automatic_reader()
    {
        var auto = Catalog.Read(Encoding.UTF8.GetBytes("""{"deaths":"12"}"""))!;
        var minecraft = Catalog.Read(Encoding.UTF8.GetBytes("""{"stats":{"minecraft:custom":{"minecraft:deaths":"12"}},"DataVersion":1}"""))!;
        var dave = Catalog.Read(SaveSamples.Dave("""{"PlayerInfo":{"m_BestReachDepth":"12"},"AchieveUserData":{"AchieveKeyToCount":{"KillFish_1":"12"}}}"""))!;

        Assert.Equal(("auto", 12L), (auto.ReaderId, auto.Metrics["deaths"]));
        Assert.False(minecraft.Metrics.ContainsKey("deaths"));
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

    [Theory]
    [InlineData("The Long Road - Part II (55.4%) - 01/01/24 00:00:00", 55)]
    [InlineData("(Autosave) Lantern Hill - I (63.2%) - 02/03/25 00:00:00", 63)]
    [InlineData("(Salvamento Automático) Poeira (86.7%) - 02/03/25 00:00:00", 86)]
    [InlineData("A Estrada (99,9%) - 01/01/24 00:00:00", 99)]
    [InlineData("The Debt (10%) - Part (2) (42.0%) - 01/01/24 00:00:00", 42)]
    [InlineData("New Start (0.0%) - 01/01/24 00:00:00", 0)]
    [InlineData("The End (100.0%) - 01/01/24 00:00:00", 100)]
    public void Red_dead_redemption_2_title_gives_the_completion_rounded_down(string title, long completion)
    {
        var reading = Catalog.Read(SaveSamples.RedDeadRedemption2(title))!;

        Assert.Equal("red-dead-redemption-2", reading.ReaderId);
        Assert.Equal("Red Dead Redemption 2", reading.GameTitle);
        AssertMetrics(reading, new() { ["completion"] = completion });
    }

    [Theory]
    [InlineData("")]
    [InlineData("The Long Road - 01/01/24 00:00:00")]
    [InlineData("The Long Road (100.1%) - 01/01/24 00:00:00")]
    [InlineData("The Long Road (50%) (101%) - 01/01/24 00:00:00")]
    [InlineData("The Long Road (-5%) - 01/01/24 00:00:00")]
    [InlineData("The Long Road (1.2.3%) - 01/01/24 00:00:00")]
    [InlineData("The Long Road (99999999999999999999999999999999%) - 01/01/24")]
    public void Red_dead_redemption_2_title_without_a_valid_percentage_has_no_reader(string title)
    {
        Assert.Null(Catalog.Read(SaveSamples.RedDeadRedemption2(title)));
    }

    [Fact]
    public void Damaged_red_dead_redemption_2_save_has_no_reader()
    {
        var valid = SaveSamples.RedDeadRedemption2("The Long Road (55.4%)");
        var otherHeader = valid.ToArray();
        otherHeader[3] = 5;
        var endless = valid.ToArray();
        for (var index = 4 + (2 * "The Long Road (55.4%)".Length); index < 0x104; index += 2)
        {
            endless[index] = (byte)'a';
        }

        Assert.NotNull(Catalog.Read(valid));
        Assert.All(
            new[] { otherHeader, endless, valid[..3], valid[..0x40], valid[..0x10F], valid[..0x110], valid[..^1], valid[..^15] },
            content => Assert.Null(Catalog.Read(content)));
    }

    [Theory]
    [InlineData("100% Nature (42.0%) - 01/01/24 00:00:00", 42)]
    [InlineData("The Long Road (10.0%) - 100% - 01/01/24 00:00:00", 10)]
    public void Red_dead_redemption_2_counts_only_percentages_between_parentheses(string title, long completion)
    {
        AssertMetrics(Catalog.Read(SaveSamples.RedDeadRedemption2(title))!, new() { ["completion"] = completion });
    }

    [Fact]
    public void Red_dead_redemption_2_title_with_invalid_utf16_still_gives_the_completion()
    {
        var content = SaveSamples.RedDeadRedemption2("? The Long Road (42.0%)");
        // A lone surrogate, written by hand because the encoder and the compiler replace it.
        content[4] = 0x00;
        content[5] = 0xD8;

        AssertMetrics(Catalog.Read(content)!, new() { ["completion"] = 42 });
    }

    [Theory]
    [InlineData("The Long Road 87.6% - 01/01/24 00:00:00")]
    [InlineData("The Long Road (\u0668\u0667%) - 01/01/24 00:00:00")]
    [InlineData("The Long Road (\uFF18\uFF17.\uFF16%) - 01/01/24 00:00:00")]
    [InlineData("The Long Road (87.6 %) - 01/01/24 00:00:00")]
    public void Red_dead_redemption_2_title_with_another_kind_of_percentage_has_no_reader(string title)
    {
        Assert.Null(Catalog.Read(SaveSamples.RedDeadRedemption2(title)));
    }

    [Fact]
    public void Red_dead_redemption_2_limits_of_the_title_and_of_the_size()
    {
        // 127 characters and the NUL fill the 256 bytes; one more leaves no room for the NUL.
        var longest = new string('a', 120) + " (55%) ";
        var full = SaveSamples.RedDeadRedemption2(longest + "a");

        Assert.Equal(127, longest.Length);
        AssertMetrics(Catalog.Read(SaveSamples.RedDeadRedemption2(longest, payloadBytes: 16))!, new() { ["completion"] = 55 });
        Assert.Null(Catalog.Read(full));
        Assert.Null(Catalog.Read(Array.Empty<byte>()));
    }

    [Fact]
    public void Red_dead_redemption_2_reading_does_not_carry_the_title()
    {
        var reading = Catalog.Read(SaveSamples.RedDeadRedemption2("Secret Mission (87.6%) - 01/01/24 00:00:00"))!;

        Assert.DoesNotContain("Secret", JsonSerializer.Serialize(reading));
    }

    private static void AssertMetrics(SaveReading reading, Dictionary<string, long> expected) =>
        Assert.Equal(expected.OrderBy(metric => metric.Key), reading.Metrics.OrderBy(metric => metric.Key));
}
