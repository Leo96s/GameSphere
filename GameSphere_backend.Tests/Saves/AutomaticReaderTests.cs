#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using Xunit;
using static GameSphere_backend.Tests.Saves.AutomaticSamples;

namespace GameSphere_backend.Tests.Saves;

public sealed class AutomaticReaderTests
{
    private const string ShortKey = "k";
    private const string MediumKey = "Zr9!qLm2";
    private const string LongKey = "9f#Kd02LmqP!x7Ab";

    // A wide deadline: these tests are about what is read, and the speed tests are about the time.
    private static readonly AutomaticReader Reader = new(TimeSpan.FromMinutes(1));

    private static readonly Dictionary<string, Func<string, byte[]>> Wrappers = new()
    {
        ["plain"] = Utf8,
        ["mark"] = text => [0xEF, 0xBB, 0xBF, .. Utf8(text)],
        ["gzip"] = text => Gzip(Utf8(text)),
        ["zlib"] = text => Zlib(Utf8(text)),
        ["base64"] = text => Base64(Utf8(text)),
        ["utf16"] = text => Utf16(Utf8(text)),
        ["utf16 big endian"] = text => Utf16(Utf8(text), bigEndian: true),
        ["utf16 without mark"] = text => Utf16(Utf8(text), mark: false),
        ["xor 1"] = text => Xor(Utf8(text), ShortKey),
        ["xor 8"] = text => Xor(Utf8(text), MediumKey),
        ["xor 16"] = text => Xor(Utf8(text), LongKey),
        ["base64 of gzip"] = text => Base64(Gzip(Utf8(text))),
        ["gzip of xor"] = text => Gzip(Xor(Utf8(text), MediumKey)),
        ["base64 of xor"] = text => Base64(Xor(Utf8(text), LongKey)),
        ["three layers"] = text => Base64(Zlib(Utf16(Utf8(text)))),
    };

    private static readonly Dictionary<string, string> Formats = new() { ["json"] = Json, ["xml"] = Xml, ["ini"] = Ini };

    public static TheoryData<string, string> Combinations()
    {
        var data = new TheoryData<string, string>();
        foreach (var format in Formats.Keys)
        {
            foreach (var wrapper in Wrappers.Keys)
            {
                data.Add(format, wrapper);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Combinations))]
    public void Same_progress_is_read_in_every_format_and_layer(string format, string wrapper)
    {
        var reading = Reader.Read(Wrappers[wrapper](Formats[format]));

        Assert.NotNull(reading);
        Assert.Equal("auto", reading.ReaderId);
        Assert.Null(reading.GameTitle);
        AssertMetrics(reading, Expected);
        Assert.DoesNotContain(PlayerName, JsonSerializer.Serialize(reading), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Key_of_the_xor_is_estimated_for_any_key_of_1_to_16_bytes()
    {
        const string letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789!#$%&";
        var random = new Random(4);
        var failed = new List<string>();
        foreach (var (format, text) in Formats)
        {
            for (var length = 1; length <= 16; length++)
            {
                var key = string.Concat(Enumerable.Range(0, length).Select(_ => letters[random.Next(letters.Length)]));
                if (Reader.Read(Xor(Utf8(text), key))?.Metrics.Count != Expected.Length)
                {
                    failed.Add($"{format} {key}");
                }
            }
        }

        Assert.Empty(failed);
    }

    [Fact]
    public void More_than_three_layers_are_not_removed()
    {
        Assert.Null(Reader.Read(Base64(Gzip(Base64(Gzip(Utf8(Json)))))));
    }

    [Theory]
    [InlineData("maxKills")]
    [InlineData("killsRequired")]
    [InlineData("sessionKills")]
    [InlineData("killGoal")]
    [InlineData("Leonor.kills")]
    [InlineData("kills2")]
    [InlineData("dailyKills")]
    [InlineData("coins")]
    [InlineData("gold")]
    [InlineData("money")]
    [InlineData("level")]
    [InlineData("missions")]
    [InlineData("distance")]
    [InlineData("distanceWalked")]
    [InlineData("killsKm")]
    [InlineData("playTime")]
    [InlineData("hoursPlayed")]
    [InlineData("secretBossKills")]
    [InlineData("completion")]
    [InlineData("boss")]
    public void Name_that_is_not_a_clear_total_gives_nothing(string name)
    {
        Assert.Null(Reader.Read(Utf8($$"""{"{{name}}":50}""")));
    }

    [Theory]
    [InlineData("kills", "mobs")]
    [InlineData("Total_Kill_Count", "mobs")]
    [InlineData("m_nEnemiesDefeated", "mobs")]
    [InlineData("playerKills", "mobs")]
    [InlineData("playersKilled", "auto:kills:player")]
    [InlineData("BOSSES_SLAIN", "auto:kills:boss")]
    [InlineData("numberOfDeaths", "deaths")]
    [InlineData("times-jumped", "jumps")]
    [InlineData("headShots", "auto:headshots")]
    [InlineData("shots fired", "auto:shots")]
    [InlineData("damage.dealt", "auto:damageDealt")]
    [InlineData("damageTaken", "auto:damageTaken")]
    [InlineData("sideQuestsCompleted", "auto:missions:side")]
    [InlineData("secretsFound", "auto:secrets")]
    [InlineData("coinsSpent", "auto:coinsSpent")]
    [InlineData("XPEarned", "auto:experience")]
    [InlineData("itemsPickedUp", "auto:items")]
    [InlineData("animalsTamed", "auto:tamed")]
    [InlineData("NPCsTalked", "auto:conversations")]
    [InlineData("percentComplete", "completion")]
    public void Clear_name_gives_its_measure(string name, string key)
    {
        AssertMetrics(Reader.Read(Utf8($$"""{"{{name}}":50}"""))!, [(key, 50)]);
    }

    [Theory]
    [InlineData("distanceMeters", "12999", "auto:distance", 12)]
    [InlineData("metresSwum", "2500", "auto:swum", 2)]
    [InlineData("kilometersDriven", "7.9", "auto:driven", 7)]
    [InlineData("milesRidden", "10", "auto:ridden", 16)]
    [InlineData("cmWalked", "350000", "auto:walked", 3)]
    public void Distance_needs_a_unit_and_comes_out_in_kilometres(string name, string value, string key, long kilometres)
    {
        AssertMetrics(Reader.Read(Utf8($$"""{"{{name}}":{{value}}}"""))!, [(key, kilometres)]);
    }

    [Theory]
    [InlineData("0.63")]
    [InlineData("1")]
    [InlineData("100.5")]
    public void Ambiguous_or_impossible_percentage_gives_nothing(string value)
    {
        Assert.Null(Reader.Read(Utf8($$"""{"completionPercentage":{{value}}}""")));
    }

    [Theory]
    [InlineData("""{"kills":{"boss":3}}""", "auto:kills:boss")]
    [InlineData("""{"kills":[{"name":"boss","value":3}]}""", "auto:kills:boss")]
    [InlineData("""[{"key":"bossKills","count":3}]""", "auto:kills:boss")]
    [InlineData("""{"list":[{"stat":"deaths","amount":3}]}""", "deaths")]
    [InlineData("<a><kills boss=\"3\"/></a>", "auto:kills:boss")]
    [InlineData("<plist version=\"1.0\"><dict><key>kills</key><dict><key>boss</key><integer>3</integer></dict></dict></plist>", "auto:kills:boss")]
    [InlineData("[kills]\nboss=3\n", "auto:kills:boss")]
    public void Names_of_pairs_and_of_the_level_above_are_used(string content, string key)
    {
        AssertMetrics(Reader.Read(Utf8(content))!, [(key, 3)]);
    }

    [Fact]
    public void Same_measure_with_different_values_is_left_out_and_with_equal_values_counts_once()
    {
        var reading = Reader.Read(Utf8("""{"kills":4,"totalKills":5,"deaths":2,"deathCount":2.9}"""))!;

        AssertMetrics(reading, [("deaths", 2)]);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("true")]
    [InlineData("1000000000001")]
    public void Impossible_value_in_a_text_format_is_never_used(string value)
    {
        Assert.Null(Reader.Read(Utf8($"kills={value}\n")));
    }

    [Fact]
    public void Save_gives_every_measure_in_the_order_of_the_dictionary()
    {
        var names = CounterVocabulary.Qualifiers.Select(qualifier => $"\"{qualifier}Kills\":1")
            .Concat(CounterVocabulary.Qualifiers.Select(qualifier => $"\"{qualifier}Deaths\":1"));

        var reading = Reader.Read(Utf8("{" + string.Join(',', names) + "}"))!;

        // Kills and deaths, whole and by kind. A "player" next to them is neutral, so no name here counts players.
        var expected = CounterVocabulary.Keys.Count(key => (key is "mobs" or "deaths"
            || key.StartsWith("auto:kills:", StringComparison.Ordinal) || key.StartsWith("auto:deaths:", StringComparison.Ordinal))
            && !key.EndsWith(":player", StringComparison.Ordinal));
        Assert.True(expected > CounterVocabulary.MaxPerGame);
        Assert.Equal(expected, reading.Metrics.Count);
        Assert.Equal(CounterVocabulary.Keys.Where(reading.Metrics.ContainsKey), reading.Metrics.Keys);
    }

    [Fact]
    public void Every_possible_measure_has_a_scale_and_fits_in_the_database()
    {
        Assert.InRange(CounterVocabulary.Concepts.Count, 55, 70);
        Assert.InRange(CounterVocabulary.Qualifiers.Count, 23, 28);
        Assert.Equal(CounterVocabulary.Keys.Count, CounterVocabulary.Keys.Distinct().Count());
        Assert.All(CounterVocabulary.Keys, key =>
        {
            Assert.True(key.Length <= SaveMetric.MaxKeyLength, key);
            Assert.True(MetricLadders.All.ContainsKey(key), key);
        });
    }

    [Theory]
    [InlineData("auto:chapters", 1, 3, 250)]
    [InlineData("auto:missions", 5, 20, 5000)]
    [InlineData("auto:items", 25, 100, 75_000)]
    [InlineData("auto:shots", 100, 1000, 1_500_000)]
    [InlineData("auto:kills:melee", 25, 100, 75_000)]
    [InlineData("auto:kills:boss", 5, 20, 5000)]
    [InlineData("auto:chapters:legendary", 1, 3, 250)]
    public void Scale_follows_the_family_of_the_concept(string key, long first, long second, long last)
    {
        var steps = MetricLadders.All[key].Steps.Select(step => step.Target).ToList();

        Assert.Equal((first, second, last), (steps[0], steps[1], steps[^1]));
        Assert.Equal(AchievementDifficulty.Unique, MetricLadders.All[key].Steps.Last().Difficulty);
    }

    [Fact]
    public void Damaged_and_hostile_files_have_no_reader()
    {
        var gzip = Gzip(Utf8(Json));
        var random = new byte[100_000];
        new Random(1).NextBytes(random);
        var encrypted = new byte[4096];
        new Random(2).NextBytes(encrypted);
        var deep = string.Concat(Enumerable.Repeat("{\"a\":", 70)) + "{\"kills\":1}" + new string('}', 70);
        var deepXml = string.Concat(Enumerable.Repeat("<a>", 70)) + "<kills>1</kills>" + string.Concat(Enumerable.Repeat("</a>", 70));
        const string dtd = "<?xml version=\"1.0\"?><!DOCTYPE a [<!ENTITY k \"5\">]><a><kills>&k;</kills></a>";

        Assert.All(
            new[] { Utf8(Json)[..^20], Utf8(Xml)[..^20], gzip[..(gzip.Length / 2)], random, encrypted, Utf8(deep), Utf8(deepXml), Utf8(dtd), Array.Empty<byte>() },
            content => Assert.Null(Reader.Read(content)));
    }

    private static void AssertMetrics(SaveReading reading, IEnumerable<(string Key, long Value)> expected) =>
        Assert.Equal(
            expected.Select(metric => $"{metric.Key}={metric.Value}").Order(StringComparer.Ordinal),
            reading.Metrics.Select(metric => $"{metric.Key}={metric.Value}").Order(StringComparer.Ordinal));
}
