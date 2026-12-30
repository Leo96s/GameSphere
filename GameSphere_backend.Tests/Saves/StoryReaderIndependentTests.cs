#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using GameSphere_backend.Features.Steam;
using Xunit;

namespace GameSphere_backend.Tests.Saves;

/// <summary>Contract of PR 8B, parts A, B.1-2, C.1-2 and D.1, derived from the contract alone.</summary>
public sealed class StoryReaderIndependentTests
{
    private static Dictionary<string, long> Marks(byte[] save) =>
        (new AutomaticReader().Read(save)?.Metrics ?? new Dictionary<string, long>())
        .Where(metric => metric.Key.StartsWith("auto:found:") || metric.Key.StartsWith("auto:done:"))
        .ToDictionary(metric => metric.Key, metric => metric.Value);

    private static string Show(Dictionary<string, long> marks) =>
        string.Join(";", marks.OrderBy(mark => mark.Key, StringComparer.Ordinal).Select(mark => $"{mark.Key}={mark.Value}"));

    private static string Read(string json) => Show(Marks(Encoding.UTF8.GetBytes(json)));

    [Theory]
    // Three or more fields of one minigame are one thing.
    [InlineData("""{"Minigame.Chess":true,"MinigameFlag.Chess_HavePlayed":true,"Minigame.Darts":true,"Minigame.Chess_Won":true}""",
        "auto:done:minigames=1;auto:found:minigames=2")]
    [InlineData("""{"Minigame.Chess":true,"Minigame.Darts":true,"Minigame.Chess_IsNew":true,"Minigame.Darts_Unlocked":true}""",
        "auto:found:minigames=2")]
    // A negation is not the thing done.
    [InlineData("""{"Puzzle.Door_NotSolved":true,"Puzzle.Gate_NotSolved":true,"gold":1}""", "")]
    [InlineData("""{"Minigame.Chess_NotPlayed":true,"Minigame.Darts_NotPlayed":true,"gold":1}""", "")]
    // A locked thing is not found.
    [InlineData("""{"Bench.0_Locked":true,"Bench.1_Locked":true,"gold":1}""", "")]
    // Discovered is never played.
    [InlineData("""{"MinigameFlag.Chess_HaveDiscovered":true,"MinigameFlag.Darts_HaveDiscovered":true}""", "auto:found:minigames=2")]
    // Only true counts.
    [InlineData("""{"Bench.a":true,"Bench.b":"true","Bench.c":"True","Bench.d":1,"Bench.e":"1","Bench.f":false,"Bench.g":"False","Bench.h":null}""",
        "auto:found:benches=3")]
    // Separators.
    [InlineData("""{"Bench.a":true,"Bench_b":true,"Bench-c":true,"Bench/d":true,"Bench:e":true}""", "auto:found:benches=5")]
    // Numbers: 0 and 10 are different benches.
    [InlineData("""{"Bench.0":true,"Bench.10":true}""", "auto:found:benches=2")]
    // Names with accents and of other alphabets are different things.
    [InlineData("""{"Bench.Café":true,"Bench.Cafú":true}""", "auto:found:benches=2")]
    [InlineData("""{"Bench.Мост":true,"Bench.Река":true}""", "auto:found:benches=2")]
    // Refused: settings, tutorials, notices, shop unlocks, other people.
    [InlineData("""{"Settings":{"Bench.0":true,"Bench.1":true},"gold":1}""", "")]
    [InlineData("""{"friends":{"Bench.0":true,"Bench.1":true},"gold":1}""", "")]
    [InlineData("""{"Tutorial":{"Bench.0":true,"Bench.1":true},"gold":1}""", "")]
    [InlineData("""{"ShopUnlocks":{"Potion.0":true,"Potion.1":true},"gold":1}""", "")]
    [InlineData("""{"SeenNotices":{"Bench.0":true,"Bench.1":true},"gold":1}""", "")]
    [InlineData("""{"Tutorial.Bench.0":true,"Bench_Seen.1":true,"Shop.Potion_2":true,"gold":1}""", "")]
    public void Marks_of_a_save(string save, string expected) => Assert.Equal(expected, Read(save));

    private static byte[] Gzip(byte[] content)
    {
        using var target = new MemoryStream();
        using (var zip = new GZipStream(target, CompressionMode.Compress))
        {
            zip.Write(content);
        }

        return target.ToArray();
    }

    [Theory]
    [InlineData("json")]
    [InlineData("loose")]
    [InlineData("xml")]
    [InlineData("ini")]
    [InlineData("base64")]
    [InlineData("gzip")]
    [InlineData("unreal-strings")]
    public void Marks_and_chapter_in_every_format(string format)
    {
        const string json = """{"Bench.0":"True","Bench.1":"True","FurthestChapter":"Invented Harbour"}""";
        var save = format switch
        {
            "json" => Encoding.UTF8.GetBytes(json),
            "loose" => "// invented\n{\"Bench.0\":\"True\",\"Bench.1\":\"True\",\"FurthestChapter\":\"Invented Harbour\",}"u8.ToArray(),
            "xml" => "<save><Bench.0>True</Bench.0><Bench.1>True</Bench.1><FurthestChapter>Invented Harbour</FurthestChapter></save>"u8.ToArray(),
            "ini" => "Bench.0=True\nBench.1=True\nFurthestChapter=Invented Harbour\n"u8.ToArray(),
            "base64" => Encoding.UTF8.GetBytes(Convert.ToBase64String(Encoding.UTF8.GetBytes(json))),
            "gzip" => Gzip(Encoding.UTF8.GetBytes(json)),
            _ => Gvas.Save(Gvas.Str("Bench.0", "True"), Gvas.Bool("Bench.1", true), Gvas.Str("FurthestChapter", "Invented Harbour")),
        };
        var reading = new AutomaticReader().Read(save);

        Assert.NotNull(reading);
        Assert.Equal("auto:found:benches=2", Show(Marks(save)));
        Assert.NotNull(reading!.Chapter);
        Assert.DoesNotContain("Invented", JsonSerializer.Serialize(reading), StringComparison.Ordinal);
    }

    [Fact]
    public void Limits_of_things_and_chapter_length()
    {
        var many = "{" + string.Join(',', Enumerable.Range(0, 700).Select(number => $"\"Bench.{number}\":true")) + "}";
        Assert.Equal("auto:found:benches=500", Read(many));
        string? Chapter(int length) =>
            new AutomaticReader().Read(Encoding.UTF8.GetBytes($$"""{"gold":1,"FurthestChapter":"{{new string('a', length)}}"}"""))?.Chapter;
        Assert.NotNull(Chapter(300));
        Assert.Null(Chapter(301));
    }

    [Fact]
    public void Reasons_of_an_unread_save()
    {
        var reader = new AutomaticReader();
        var random = new byte[8192];
        new Random(7).NextBytes(random);

        Assert.Equal("encrypted", reader.WhyUnread(random));
        Assert.Equal("nothing", reader.WhyUnread("""{"colour":"blue","nickname":"x"}"""u8.ToArray()));
        Assert.Equal("unknown", reader.WhyUnread("just some words !!"u8.ToArray()));
        Assert.Equal("unknown", reader.WhyUnread(Array.Empty<byte>()));
        Assert.Equal("limit", new AutomaticReader(TimeSpan.Zero).WhyUnread("""{"a":1}"""u8.ToArray()));
    }

    private static (string Key, long? Number)? Ask(string sentence) => ((string, long?)?)typeof(SteamRepeats)
        .GetMethod("Ask", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [sentence]);

    [Theory]
    [InlineData("Win 10 matches in one day")]
    [InlineData("Win 10 matches without dying")]
    [InlineData("Win 10 matches 2 times")]
    [InlineData("Win ten matches")]
    [InlineData("Reach level 10")]
    [InlineData("Win 10 ranked matches")]
    [InlineData("Win 10 online matches")]
    [InlineData("Kill 10 golden enemies")]
    [InlineData("Find 10 secret benches")]
    [InlineData("Collect 10 red potions")]
    public void A_sentence_with_another_condition_asks_nothing(string sentence) => Assert.Null(Ask(sentence));

    [Theory]
    [InlineData("Complete all chapters")]
    [InlineData("Finish all chapters")]
    public void All_chapters_is_not_read_as_the_chapters_passed_so_far(string sentence) => Assert.Null(Ask(sentence));
}
