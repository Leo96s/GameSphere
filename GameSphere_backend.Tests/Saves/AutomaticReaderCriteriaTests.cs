#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using Xunit;
using static GameSphere_backend.Tests.Saves.AutomaticSamples;

namespace GameSphere_backend.Tests.Saves;

public sealed class AutomaticReaderCriteriaTests
{
    // A wide deadline: these tests are about what is read, and the speed tests are about the time.
    private static readonly AutomaticReader Reader = new(TimeSpan.FromMinutes(1));

    private static readonly Dictionary<string, Func<byte[], byte[]>> Outer = new()
    {
        ["gzip"] = Gzip,
        ["zlib"] = Zlib,
        ["base64"] = Base64,
        ["xor"] = content => Xor(content, "Zr9!qLm2"),
    };

    private static readonly Dictionary<string, Func<byte[], byte[]>> Inner = new()
    {
        ["gzip"] = Gzip,
        ["zlib"] = Zlib,
        ["base64"] = Base64,
        ["utf16"] = content => Utf16(content),
        ["utf16 big endian without mark"] = content => Utf16(content, bigEndian: true, mark: false),
        ["xor"] = content => Xor(content, "9f#Kd02LmqP!x7Ab"),
    };

    private static readonly Dictionary<string, string> Formats = new() { ["json"] = Json, ["xml"] = Xml, ["ini"] = Ini };

    // A XOR around compressed bytes is left out: the key cannot be estimated from content that is not text.
    public static TheoryData<string, string, string> Pairs()
    {
        var data = new TheoryData<string, string, string>();
        foreach (var format in Formats.Keys)
        {
            foreach (var outer in Outer.Keys)
            {
                foreach (var inner in Inner.Keys.Where(inner => outer != "xor" || inner is "base64" or "utf16"))
                {
                    data.Add(format, outer, inner);
                }
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Pairs))]
    public void Two_layers_together_give_the_same_progress(string format, string outer, string inner)
    {
        var content = Outer[outer](Inner[inner](Utf8(Formats[format])));

        // A XOR around another layer is left out: the save stays without a reader.
        if (outer == "xor")
        {
            Assert.Null(Reader.Read(content));
            return;
        }

        AssertExpected(Reader.Read(content));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8)]
    [InlineData(16)]
    public void Xor_key_of_any_bytes_is_estimated(int length)
    {
        var random = new Random(length);
        var failed = new List<string>();
        foreach (var (format, text) in Formats)
        {
            for (var attempt = 0; attempt < 20; attempt++)
            {
                var key = new byte[length];
                do
                {
                    random.NextBytes(key);
                }
                while (key.All(value => value == 0));

                var content = Utf8(text).Select((value, index) => (byte)(value ^ key[index % key.Length])).ToArray();
                if (Reader.Read(content)?.Metrics.Count != Expected.Length)
                {
                    failed.Add($"{format} {Convert.ToHexString(key)}");
                }
            }
        }

        Assert.Empty(failed);
    }

    [Theory]
    [InlineData("""{"max":{"kills":500}}""")]
    [InlineData("""{"goal":{"kills":500}}""")]
    [InlineData("""{"goals":[{"kills":500}]}""")]
    [InlineData("""{"limits":{"deaths":500}}""")]
    [InlineData("""{"requirements":{"kills":50}}""")]
    [InlineData("""{"target":{"jumps":50}}""")]
    [InlineData("""{"session":{"kills":5}}""")]
    [InlineData("""{"daily":{"kills":5}}""")]
    [InlineData("""{"max":[{"name":"kills","value":500}]}""")]
    [InlineData("""{"max":{"kills":{"boss":5}}}""")]
    [InlineData("<save><requirements><kills>50</kills></requirements></save>")]
    [InlineData("<requirements><kills>50</kills></requirements>")]
    [InlineData("<save><goal kills=\"50\"/></save>")]
    [InlineData("<save><daily><stat name=\"kills\" value=\"5\"/></daily></save>")]
    [InlineData("<save><limit name=\"kills\" value=\"500\"/></save>")]
    [InlineData("[max]\nkills=500\n")]
    [InlineData("[session]\ndeaths=5\n")]
    [InlineData("[daily]\nkills=5\n")]
    public void Limit_goal_session_or_daily_named_by_the_level_above_gives_nothing(string content)
    {
        AssertNothing(content);
    }

    [Theory]
    [InlineData("""{"wallet":{"coins":500,"gold":20,"money":3,"gems":4,"credits":9}}""")]
    [InlineData("""{"balance":[{"name":"coins","value":500}]}""")]
    [InlineData("""{"playTime":{"total":500}}""")]
    [InlineData("""{"totalPlayTime":500,"playtimeSeconds":9,"timePlayed":8,"minutesPlayed":7}""")]
    [InlineData("""{"maxDeaths":3,"bestKills":4,"recordJumps":5,"currentKills":6,"lastRunKills":7}""")]
    public void Balances_play_time_and_records_give_nothing(string content)
    {
        AssertNothing(content);
    }

    [Theory]
    [InlineData("""{"players":[{"name":"Zyxqua","kills":3,"deaths":1},{"name":"Vorblax","kills":9,"deaths":2}]}""")]
    [InlineData("""{"players":{"Zyxqua":{"kills":3},"Vorblax":{"kills":9}}}""")]
    [InlineData("<players><player name=\"Zyxqua\" kills=\"3\"/><player name=\"Vorblax\" kills=\"9\"/></players>")]
    [InlineData("[Zyxqua]\nkills=3\n[Vorblax]\nkills=9\n")]
    [InlineData("""{"players":[{"name":"Zyxqua","value":3},{"name":"Vorblax","value":9}]}""")]
    [InlineData("""{"kills":[{"name":"Zyxqua","value":3},{"name":"Vorblax","value":9}]}""")]
    public void List_of_several_players_gives_nothing(string content)
    {
        AssertNothing(content);
    }

    [Theory]
    [InlineData("""{"kills":4,"stats":{"totalKills":5}}""")]
    [InlineData("<a kills=\"4\"><kills>5</kills></a>")]
    [InlineData("[a]\nkills=4\n[b]\nkills=5\n")]
    [InlineData("""{"distanceWalkedKm":14,"distanceWalkedMeters":15000}""")]
    public void Ambiguous_values_give_nothing(string content)
    {
        AssertNothing(content);
    }

    [Theory]
    [InlineData("distanceWalkedMeters", "distanceWalkedCm", 100_000)]
    [InlineData("distanceWalkedKm", "distanceWalkedMeters", 1000)]
    public void Whole_kilometres_are_not_rounded_to_the_one_below(string first, string second, long factor)
    {
        for (var kilometres = 1; kilometres <= 1000; kilometres++)
        {
            foreach (var (name, value) in new[] { (first, kilometres * (first.EndsWith("Km", StringComparison.Ordinal) ? 1L : 1000L)), (second, kilometres * factor) })
            {
                var reading = Reader.Read(Utf8($$"""{"{{name}}":{{value}}}"""));

                Assert.Equal(kilometres, reading!.Metrics["auto:walked"]);
            }
        }
    }

    [Fact]
    public void Values_at_both_ends_of_the_range_are_accepted_and_rounded_down()
    {
        var reading = Reader.Read(Utf8("""{"kills":1000000000000,"deaths":0,"jumps":7.999}"""))!;

        Assert.Equal((1_000_000_000_000L, 0L, 7L), (reading.Metrics["mobs"], reading.Metrics["deaths"], reading.Metrics["jumps"]));
    }

    [Fact]
    public void Damaged_content_in_any_layer_never_throws()
    {
        var samples = Formats.Values.SelectMany(text => new[]
        {
            Utf8(text), Gzip(Utf8(text)), Zlib(Utf8(text)), Base64(Utf8(text)), Utf16(Utf8(text)),
            Utf16(Utf8(text), mark: false), Xor(Utf8(text), "Zr9!qLm2"), Base64(Gzip(Utf8(text))),
        }).ToList();
        var random = new Random(11);
        foreach (var sample in samples)
        {
            for (var attempt = 0; attempt < 60; attempt++)
            {
                var damaged = sample[..random.Next(1, sample.Length + 1)].ToArray();
                for (var changes = random.Next(4); changes > 0; changes--)
                {
                    damaged[random.Next(damaged.Length)] = (byte)random.Next(256);
                }

                var error = Record.Exception(() => Reader.Read(damaged));

                Assert.True(error is null, $"{Convert.ToHexString(damaged)}: {error}");
            }
        }
    }

    [Theory]
    [InlineData("\uFEFF")]
    [InlineData("<")]
    [InlineData("{")]
    [InlineData("[")]
    [InlineData("<a>")]
    [InlineData("<?xml version=\"1.0\"?>")]
    [InlineData("<!DOCTYPE a SYSTEM \"file:///etc/hostname\"><a><kills>1</kills></a>")]
    [InlineData("{\"\\uD800\":1}")]
    [InlineData("{\"name\":\"\\uD800\",\"value\":1}")]
    [InlineData("H4sIAAAAAAAA")]
    public void Malformed_text_has_no_reader(string content)
    {
        Assert.Null(Reader.Read(Utf8(content)));
    }

    private static void AssertNothing(string content)
    {
        var reading = Reader.Read(Utf8(content));

        Assert.True(reading is null, reading is null ? null : string.Join(", ", reading.Metrics.Select(metric => $"{metric.Key}={metric.Value}")));
    }

    private static void AssertExpected(SaveReading? reading)
    {
        Assert.NotNull(reading);
        Assert.Equal(
            Expected.Select(metric => $"{metric.Key}={metric.Value}").Order(StringComparer.Ordinal),
            reading.Metrics.Select(metric => $"{metric.Key}={metric.Value}").Order(StringComparer.Ordinal));
    }
}
