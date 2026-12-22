#nullable enable

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Saves.Readers;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;
using static GameSphere_backend.Tests.Saves.RedDeadRedemption2Samples;

namespace GameSphere_backend.Tests.Saves;

public sealed class RedDeadRedemption2StatsTests
{
    private const string Title = "The Long Road (87.6%) - 01/01/24 00:00:00";

    private static SaveReading Read(byte[] content, string? key = null) =>
        new RedDeadRedemption2Reader(Options.Create(new RedDeadRedemption2Options { Key = key ?? KeyText })).Read(content)!;

    private static void AssertOnlyCompletion(SaveReading reading)
    {
        Assert.Equal("red-dead-redemption-2", reading.ReaderId);
        Assert.Equal(new Dictionary<string, long> { ["completion"] = 87 }, reading.Metrics);
    }

    [Fact]
    public void Hash_of_the_names_is_the_known_one() => Assert.Equal(0x180A2FDDu, Hash("animal_kills"));

    [Fact]
    public void Save_gives_the_28_measures_and_the_completion()
    {
        var reading = Read(Full());

        Assert.Equal(29, EverythingMetrics.Count);
        Assert.Equal(EverythingMetrics.OrderBy(metric => metric.Key), reading.Metrics.OrderBy(metric => metric.Key));
        Assert.False(reading.AwaitsKey);
        Assert.All(reading.Metrics.Keys, key => Assert.InRange(key.Length, 1, SaveMetric.MaxKeyLength));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a key")]
    [InlineData("0001")]
    public void Without_a_usable_key_only_the_completion_is_read_and_the_save_waits_for_it(string key)
    {
        var reading = Read(Full(), key);

        AssertOnlyCompletion(reading);
        Assert.True(reading.AwaitsKey);
    }

    public static TheoryData<string> Broken => new()
    {
        "wrong key", "signature", "sum", "content after the sum", "missing table", "repeated table", "table not of rows",
        "table past the end", "table offset overflow", "no percentage", "other percentage", "percentage in the other table",
        "repeated percentage", "section past the end", "empty section", "checksum region too long", "short",
    };

    [Theory]
    [MemberData(nameof(Broken))]
    public void Anything_that_does_not_match_gives_only_the_completion(string problem)
    {
        var (single, detailed) = Everything();
        var content = problem switch
        {
            "signature" => Save(Title, single, detailed, beforeSum: plain => plain[0] = (byte)'X'),
            "sum" => Save(Title, single, detailed, afterSum: plain => plain[plain.AsSpan().LastIndexOf("CHKS"u8) + 12]++),
            "content after the sum" => Save(Title, single, detailed, afterSum: plain => plain[PsinStart + 20]++),
            "missing table" => Save(Title, single, detailed, entries: map => [map[0]]),
            "repeated table" => Save(Title, single, detailed, entries: map => [map[0], map[1], map[1]]),
            "table not of rows" => Save(Title, single, detailed, entries: map => [map[0], map[1] with { Size = map[1].Size - 1 }]),
            "table past the end" => Save(Title, single, detailed, entries: map => [map[0], map[1] with { Size = 12_000_000 }]),
            "table offset overflow" => Save(Title, single, detailed, entries: map => [map[0], map[1] with { Offset = uint.MaxValue }]),
            "no percentage" => Save(Title, single[1..], detailed),
            "other percentage" => Save(Title, [Float("total_progress_made", 87.8f), .. single[1..]], detailed),
            "percentage in the other table" => Save(Title, single[1..], [single[0], .. detailed]),
            "repeated percentage" => Save(Title, [.. single, single[0]], detailed),
            "section past the end" => Save(Title, single, detailed, beforeSum: plain =>
                BinaryPrimitives.WriteUInt32BigEndian(plain.AsSpan(PsinStart + 4), uint.MaxValue)),
            "empty section" => Save(Title, single, detailed, beforeSum: plain =>
                BinaryPrimitives.WriteUInt32BigEndian(plain.AsSpan(PsinStart + 4), 0)),
            "checksum region too long" => Save(Title, single, detailed, afterSum: plain =>
                BinaryPrimitives.WriteUInt32BigEndian(plain.AsSpan(plain.AsSpan().LastIndexOf("CHKS"u8) + 8), uint.MaxValue)),
            "short" => Encrypt(Title, "RSAV"u8.ToArray().Concat(new byte[12]).ToArray()),
            _ => Full(),
        };
        var key = problem == "wrong key" ? new string('F', 64) : null;

        var reading = Read(content, key);

        AssertOnlyCompletion(reading);
        // Only a first block without the signature says that the key is not the one of the save.
        Assert.Equal(problem is "wrong key" or "signature", reading.AwaitsKey);
    }

    [Fact]
    public void Null_key_is_accepted_as_no_key()
    {
        var options = new RedDeadRedemption2Options { Key = null! };
        var log = new ListLogger();

        var reading = new RedDeadRedemption2Reader(Options.Create(options)).Read(Full())!;

        Assert.Null(options.KeyBytes());
        Assert.True(new RedDeadRedemption2OptionsValidator(log).Validate(null, options).Succeeded);
        Assert.Empty(log.Messages);
        AssertOnlyCompletion(reading);
        Assert.True(reading.AwaitsKey);
    }

    [Fact]
    public void Sum_with_one_invalid_detail_has_no_value()
    {
        var reading = Read(Save(
            Title,
            [Float("total_progress_made", 87.6f)],
            [
                Int("skinned", 5, "deer"), Int("skinned", -1, "elk"),
                Int("pick", 3, "sage"), Int("pick", 1_000_000_001, "mint"),
                Float("dist", 2000f, "walking"), Float("dist", float.PositiveInfinity, "running"),
                Int("made", 4, "tonic"), Int("made", 6, "arrow"),
            ]));

        Assert.Equal(
            new Dictionary<string, long> { ["completion"] = 87, ["rdr2Crafted"] = 10 }.OrderBy(metric => metric.Key),
            reading.Metrics.OrderBy(metric => metric.Key));
    }

    [Theory]
    [InlineData("87.6", 87.64f, true)]
    [InlineData("87.6", 87.6f, true)]
    [InlineData("87.6", 87.75f, false)]
    [InlineData("87.6", 87.48f, false)]
    public void Percentage_of_the_table_matches_the_title_with_a_tolerance(string title, float total, bool matches)
    {
        var reading = Read(Save($"Road ({title}%)", [Float("total_progress_made", total), Int("headshots", 1)], []));

        Assert.Equal(matches, reading.Metrics.ContainsKey("rdr2Headshots"));
    }

    [Fact]
    public void Missing_invalid_and_ambiguous_values_are_left_out()
    {
        var reading = Read(Save(
            Title,
            [
                Float("total_progress_made", 87.6f), Int("headshots", -1), Int("hits", 1_000_000_001), Int("disarms", 1_000_000_000),
                Float("furthest_kill", float.NaN), Float("total_lbs_of_fish_caught", float.PositiveInfinity),
                Int("throws", 3), Int("throws", 4), Int("kills", 5), Int("hatshots", 0),
            ],
            [
                Int("kills", 5), Int("skinned", 2, "deer"), Int("skinned", 3, "deer"), Int("skinned", 3, "elk"),
                Int("tracked", -5, "deer"), Float("dist", -1f, "mount"), Float("dist", 2000f, "walking"),
                Int("pick", 600_000_000, "a"), Int("pick", 600_000_000, "b"),
            ]));

        Assert.Equal(
            new Dictionary<string, long> { ["completion"] = 87, ["rdr2Disarms"] = 1_000_000_000, ["rdr2Hatshots"] = 0, ["rdr2Walked"] = 2 }
                .OrderBy(metric => metric.Key),
            reading.Metrics.OrderBy(metric => metric.Key));
    }

    [Theory]
    [InlineData("animal_kills", 0x180A2FDDu)]
    [InlineData("kills", 0x9752184Eu)]
    [InlineData("total_progress_made", 0x486CDCFFu)]
    [InlineData("headshots", 0x52BC41FAu)]
    [InlineData("dist", 0xD27AC355u)]
    [InlineData("mount", 0xA07A1994u)]
    public void Hash_of_the_samples_matches_values_computed_apart(string name, uint hash) => Assert.Equal(hash, Hash(name));

    // Every measure has its own value, so that two names that are swapped cannot go unnoticed.
    [Fact]
    public void Each_of_the_28_names_fills_its_own_measure()
    {
        Row[] single =
        [
            Float("total_progress_made", 87.6f),
            Int("kills", 101), Int("headshots", 102), Int("hits", 103), Int("disarms", 104), Int("hatshots", 105),
            Int("executions", 106), Int("unarmed_ped_hits", 107), Int("melee_counters", 108), Int("throws", 109),
            Float("furthest_kill", 110.99f), Int("special_ability_active_num", 111), Int("times_lassoed", 112),
            Int("times_hogtied", 113), Int("fish_caught", 116),
            Float("total_lbs_of_fish_caught", 258f),
            Int("provision_items_used", 120), Int("medicine_items_used", 121),
            Int("gang_ambush_encountered", 125),
            Int("unique_beats_completed", 126), Int("survived_freefalls", 127), Int("shack_found", 128),
        ];
        Row[] detailed =
        [
            Int("skinned", 114, "elk"), Int("tracked", 115, "elk"), Int("pick", 118, "sage"), Int("made", 119, "tonic"),
            Float("dist", 122_999f, "mount"), Float("dist", 123_999f, "walking"), Int("looted", 124, "humans"),
        ];

        var reading = Read(Save(Title, single, detailed));

        var expected = new Dictionary<string, long>
        {
            ["completion"] = 87, ["rdr2Kills"] = 101, ["rdr2Headshots"] = 102, ["rdr2Hits"] = 103, ["rdr2Disarms"] = 104,
            ["rdr2Hatshots"] = 105, ["rdr2Executions"] = 106, ["rdr2MeleeHits"] = 107, ["rdr2Counters"] = 108,
            ["rdr2Throws"] = 109, ["rdr2FurthestKill"] = 110, ["rdr2DeadEye"] = 111, ["rdr2Lassoed"] = 112,
            ["rdr2Hogtied"] = 113, ["rdr2Skinned"] = 114, ["rdr2Tracked"] = 115, ["rdr2Fish"] = 116, ["rdr2FishWeight"] = 117,
            ["rdr2Plants"] = 118, ["rdr2Crafted"] = 119, ["rdr2Provisions"] = 120, ["rdr2Medicine"] = 121,
            ["rdr2Ridden"] = 122, ["rdr2Walked"] = 123, ["rdr2Looted"] = 124, ["rdr2Ambushes"] = 125,
            ["rdr2UniqueEncounters"] = 126, ["rdr2Freefalls"] = 127, ["rdr2Shacks"] = 128,
        };
        Assert.Equal(expected.OrderBy(metric => metric.Key), reading.Metrics.OrderBy(metric => metric.Key));
    }

    [Fact]
    public void Large_integers_are_exact_and_impossible_floats_are_left_out()
    {
        var reading = Read(Save(
            Title,
            [
                Float("total_progress_made", 87.6f), Int("headshots", 16_777_217), Int("hits", 999_999_999),
                Float("furthest_kill", -1f), Float("total_lbs_of_fish_caught", float.NegativeInfinity),
            ],
            [
                Int("skinned", 16_777_216, "deer"), Int("skinned", 1, "elk"),
                Float("dist", float.NaN, "mount"), Float("dist", 2e9f, "walking"),
            ]));

        Assert.Equal(
            new Dictionary<string, long>
            {
                ["completion"] = 87, ["rdr2Headshots"] = 16_777_217, ["rdr2Hits"] = 999_999_999, ["rdr2Skinned"] = 16_777_217,
            }.OrderBy(metric => metric.Key),
            reading.Metrics.OrderBy(metric => metric.Key));
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(-87.6f)]
    public void Impossible_percentage_in_the_table_gives_only_the_completion(float total) =>
        AssertOnlyCompletion(Read(Save(Title, [Float("total_progress_made", total), Int("headshots", 1)], [])));

    [Theory]
    [InlineData("map count")]
    [InlineData("table size")]
    [InlineData("map offset and size")]
    [InlineData("checksum section size")]
    public void Lying_numbers_close_to_the_largest_give_only_the_completion(string problem)
    {
        var (single, detailed) = Everything();
        var content = problem switch
        {
            "map count" => Save(Title, single, detailed, beforeSum: plain => BinaryPrimitives.WriteUInt16BigEndian(
                plain.AsSpan(plain.AsSpan().LastIndexOf("PMAP"u8) + 0x10), ushort.MaxValue)),
            // A multiple of 12, the size of a row.
            "table size" => Save(Title, single, detailed, entries: map => [map[0], map[1] with { Size = 0xFFFF_FFFC }]),
            "map offset and size" => Save(Title, single, detailed, entries: map => [map[0], map[1] with { Offset = 0xFFFF_FFF0, Size = 24 }]),
            _ => Save(Title, single, detailed, afterSum: plain => BinaryPrimitives.WriteUInt32BigEndian(
                plain.AsSpan(plain.AsSpan().LastIndexOf("CHKS"u8) + 4), 0xFFFF_FFF0)),
        };

        AssertOnlyCompletion(Read(content));
    }

    [Theory]
    [InlineData(63, "", false)]
    [InlineData(64, "0", false)]
    [InlineData(63, "G", false)]
    [InlineData(64, "", true)]
    public void Key_needs_exactly_64_hexadecimal_characters(int kept, string added, bool usable)
    {
        var key = $"  {KeyText[..kept].ToLowerInvariant()}{added}\n";

        var reading = Read(Full(), key);

        Assert.Equal(usable ? 29 : 1, reading.Metrics.Count);
        Assert.Equal(!usable, reading.AwaitsKey);
    }

    // The scales as the approved plan writes them.
    [Theory]
    [InlineData("rdr2Kills", "10 50 150 | 300 600 | 1000 1500 | 2500 | 5000 | 10000")]
    [InlineData("rdr2Headshots", "5 25 75 | 150 300 | 500 800 | 1500 | 3000 | 6000")]
    [InlineData("rdr2Hits", "25 100 300 | 600 1200 | 2000 3000 | 5000 | 10000 | 20000")]
    [InlineData("rdr2Disarms", "1 5 10 | 20 35 | 50 75 | 120 | 250 | 500")]
    [InlineData("rdr2Hatshots", "1 10 25 | 50 80 | 120 170 | 250 | 500 | 1000")]
    [InlineData("rdr2Executions", "1 3 | 6 10 | 15 25 | 50 | 100 | 200")]
    [InlineData("rdr2MeleeHits", "10 50 120 | 250 400 | 600 900 | 1500 | 3000 | 6000")]
    [InlineData("rdr2Counters", "1 5 | 10 20 | 30 50 | 80 | 160 | 300")]
    [InlineData("rdr2Throws", "1 10 25 | 50 75 | 100 150 | 250 | 500 | 1000")]
    [InlineData("rdr2FurthestKill", "20 40 | 60 80 | 100 130 | 160 | 200 | 300")]
    [InlineData("rdr2DeadEye", "10 50 150 | 300 600 | 1000 2000 | 3500 | 7000 | 15000")]
    [InlineData("rdr2Lassoed", "1 3 | 7 12 | 20 30 | 50 | 100 | 200")]
    [InlineData("rdr2Hogtied", "1 3 | 7 12 | 20 30 | 50 | 100 | 200")]
    [InlineData("rdr2Skinned", "1 10 30 | 75 150 | 300 600 | 1000 | 2000 | 5000")]
    [InlineData("rdr2Tracked", "1 10 25 | 50 100 | 200 350 | 600 | 1200 | 2500")]
    [InlineData("rdr2Fish", "1 5 10 | 20 35 | 50 80 | 120 | 250 | 500")]
    [InlineData("rdr2FishWeight", "5 20 | 50 100 | 250 500 | 1000 | 2000 | 4000")]
    [InlineData("rdr2Plants", "1 10 25 | 50 100 | 175 250 | 400 | 800 | 1600")]
    [InlineData("rdr2Crafted", "1 10 20 | 35 60 | 100 175 | 300 | 600 | 1200")]
    [InlineData("rdr2Provisions", "5 20 50 | 100 175 | 275 400 | 600 | 1200 | 2500")]
    [InlineData("rdr2Medicine", "5 20 50 | 80 140 | 220 320 | 500 | 1000 | 2000")]
    [InlineData("rdr2Ridden", "5 25 75 | 150 300 | 450 600 | 900 | 1800 | 4000")]
    [InlineData("rdr2Walked", "2 10 25 | 50 90 | 140 200 | 350 | 700 | 1500")]
    [InlineData("rdr2Looted", "5 25 75 | 150 300 | 450 650 | 1000 | 2000 | 4000")]
    [InlineData("rdr2Ambushes", "1 3 | 6 10 | 15 20 | 35 | 70 | 150")]
    [InlineData("rdr2UniqueEncounters", "5 15 | 30 45 | 60 75 | 90")]
    [InlineData("rdr2Freefalls", "1 5 15 | 25 45 | 70 100 | 150 | 300 | 600")]
    [InlineData("rdr2Shacks", "1 3 | 5 8 | 12 | 15")]
    public void Scale_is_the_one_of_the_plan(string metric, string plan)
    {
        var expected = plan.Split('|')
            .SelectMany((group, difficulty) => group.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(target => ((AchievementDifficulty)Enum.GetValues<AchievementDifficulty>().GetValue(difficulty)!, long.Parse(target))))
            .ToList();

        Assert.Equal(expected, MetricLadders.All[metric].Steps);
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("secret-that-is-not-hexadecimal", 1)]
    public void Badly_written_key_warns_without_showing_it(string key, int warnings)
    {
        var log = new ListLogger();

        var result = new RedDeadRedemption2OptionsValidator(log).Validate(null, new RedDeadRedemption2Options { Key = key });

        Assert.True(result.Succeeded);
        Assert.Equal(warnings, log.Messages.Count);
        Assert.DoesNotContain(log.Messages, message => message.Contains("secret-that", StringComparison.Ordinal));
    }

    [Fact]
    public void Statistics_have_266_achievements_with_growing_targets()
    {
        var ladders = MetricLadders.All.Where(ladder => ladder.Key.StartsWith("rdr2", StringComparison.Ordinal)).ToList();

        Assert.Equal(
            EverythingMetrics.Keys.Where(key => key != "completion").OrderBy(key => key),
            ladders.Select(ladder => ladder.Key).OrderBy(key => key));
        Assert.Equal(266, ladders.Sum(ladder => ladder.Value.Steps.Count()));
        Assert.All(ladders, ladder => Assert.False(ladder.Value.FixedTargets));
        for (var seed = 0; seed < 200; seed++)
        {
            var set = AchievementGenerator.Generate("red-dead-redemption-2", ladders.Select(ladder => ladder.Key), new Random(seed));
            Assert.All(set.GroupBy(achievement => achievement.Metric), group =>
            {
                var targets = group.OrderBy(achievement => achievement.Tier).Select(achievement => achievement.Target).ToList();
                Assert.Equal(targets.Order().Distinct(), targets);
                Assert.True(targets[^1] <= MetricLadders.All[group.Key].Steps.Last().Target);
            });
        }
    }

    private sealed class ListLogger : ILogger<RedDeadRedemption2OptionsValidator>
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Add(formatter(state, exception));
    }
}
