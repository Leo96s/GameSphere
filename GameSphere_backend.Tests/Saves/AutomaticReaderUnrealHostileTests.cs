#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using Xunit;
using static GameSphere_backend.Tests.Saves.AutomaticSamples;
using static GameSphere_backend.Tests.Saves.Gvas;

namespace GameSphere_backend.Tests.Saves;

/// <summary>Cut, changed, absurd and very deep Unreal saves.</summary>
[Collection(TimedTests.Name)]
public sealed class AutomaticReaderUnrealHostileTests
{
    private static byte[] Sample() => Save(
        Int("kills", 3), Str("title", "Coração"), Struct("player", Int("level", 4)), RawStruct("at", "Vector", new byte[12]),
        Array("unlockedWeapons", "StrProperty", Text("a")), Structs("collectedSkins", [Int("id", 1)]),
        Set("foundSecrets", "IntProperty", 0, Number(1)), Map("Kills", "StrProperty", "IntProperty", (Text("boss"), Number(4))));

    [Fact]
    public void Save_cut_at_any_position_is_handled_without_errors()
    {
        var save = Sample();
        var end = save.Length - 4;
        var properties = Header().Length;
        // Every position of the properties, where each type of them is cut. The header is the same in every save.
        var cuts = Enumerable.Range(0, save.Length).Where(length => length >= properties || length % 7 == 0).ToArray();
        Read(cuts.Select(length => save[..length]).ToArray(), (index, reading) =>
            // Only what is after the last "None" can be missing.
            Assert.Equal(cuts[index] >= end, reading is not null));
    }

    [Fact]
    public void Save_with_changed_bytes_is_handled_without_errors()
    {
        var save = Sample();
        var random = new Random(11);
        var changed = Enumerable.Range(0, 200).Select(round =>
        {
            var content = save.ToArray();
            for (var count = 0; count <= round % 4; count++)
            {
                var position = random.Next(content.Length);
                content[position] = (byte)(round % 2 == 0 ? random.Next(256) : 0xFF);
            }

            return content;
        }).ToArray();

        Read(changed, (_, _) => { });
    }

    /// <summary>Two at a time, as many as the reader takes, each within the 2 seconds.</summary>
    private static void Read(byte[][] cases, Action<int, SaveReading?> check)
    {
        var reader = new AutomaticReader();
        Parallel.For(0, cases.Length, new ParallelOptions { MaxDegreeOfParallelism = 2 }, index =>
        {
            var clock = Stopwatch.StartNew();
            var reading = reader.Read(cases[index]);

            Assert.True(clock.Elapsed.TotalSeconds < 2, $"Case {index} took {clock.Elapsed}.");
            check(index, reading);
        });
    }

    [Theory]
    [InlineData(int.MaxValue)]
    [InlineData(int.MinValue)]
    [InlineData(-1)]
    [InlineData(100_000_000)]
    public void Absurd_sizes_and_counts_do_not_reserve_memory(int number)
    {
        var header = Header();
        var count = Number(number);
        byte[][] cases =
        [
            Join(header, count),
            Join(header, Text("x"), count),
            Join(header, Text("x"), Text("IntProperty"), count, Number(0), [0], List()),
            Save(Property("unlockedWeapons", "ArrayProperty", count, Text("IntProperty"))),
            Save(Property("unlockedWeapons", "SetProperty", Join(Number(0), count), Text("IntProperty"))),
            Save(Property("Kills", "MapProperty", Join(Number(0), count), Join(Text("StrProperty"), Text("IntProperty")))),
            Save(Property("collectedSkins", "ArrayProperty", count, Text("StructProperty"))),
            // The amount of custom versions of the header.
            Join(header[..(4 + 12 + 10 + Text("++UE5+Release-5.3").Length + 4)], count),
        ];
        var reader = new AutomaticReader();
        foreach (var content in cases)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            var clock = Stopwatch.StartNew();

            Assert.Null(reader.Read(content));

            Assert.True(clock.Elapsed.TotalSeconds < 2, $"Case {System.Array.IndexOf(cases, content)} took {clock.Elapsed}.");
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.True(allocated < 4 * 1024 * 1024, $"Case {System.Array.IndexOf(cases, content)} allocated {allocated} bytes.");
        }
    }

    [Fact]
    public void Levels_beyond_the_limit_refuse_the_file()
    {
        static byte[] Deep(int levels)
        {
            var inside = Int("kills", 1);
            for (var level = 1; level < levels; level++)
            {
                inside = Struct("a", inside);
            }

            return Save(inside);
        }

        var reader = new AutomaticReader();
        Assert.NotNull(reader.Read(Deep(ReadBudgetDepth)));
        Assert.Null(reader.Read(Deep(ReadBudgetDepth + 1)));
        var clock = Stopwatch.StartNew();
        Assert.Null(reader.Read(Deep(5000)));
        Assert.True(clock.Elapsed.TotalSeconds < 2, $"Took {clock.Elapsed}.");
    }

    private const int ReadBudgetDepth = 64;

    [Fact]
    public void Heavy_saves_are_handled_in_less_than_2_seconds()
    {
        const int size = SaveReaderCatalog.MaxBytes;
        static byte[] Many(byte[] property, int bytes) =>
            Join(Header(), Join(Enumerable.Repeat(property, (bytes - 1000) / property.Length).ToArray()), Int("kills", 1), List());

        var numbers = Many(Int("a", 1), size);
        var skipped = Many(Property("a", "X", []), size);
        var vectors = Many(RawStruct("a", "Vector", new byte[24]), size);
        var half = Many(RawStruct("a", "B", Int("kills", 1)), size);
        var emptyStructs = Gzip(Save(Int("kills", 1), Structs("x", Enumerable.Repeat(System.Array.Empty<byte[]>(), 1_000_000).ToArray())));
        var texts = Save(Int("kills", 1), Array("unlockedWeapons", "StrProperty", Enumerable.Range(0, 500_000).Select(index => Text($"{index}")).ToArray()));
        var long_ = Save(Int("kills", 1), Str("a", new string('a', size - 1000)));
        // Grows past 32 MB when written as JSON.
        var escaped = Save(Int("kills", 1), Str("a", new string('\u0001', size - 1000)));
        var bomb = Gzip(Save(Int("kills", 1), Array("Image", "ByteProperty", Enumerable.Repeat(new byte[1024 * 1024], 40).ToArray())));
        var indexed = Join(Header(), Join(Enumerable.Range(0, 180_000)
            .Select(index => Property($"a{index}", "IntProperty", Number(1), index: 1)).ToArray()), Int("kills", 1), List());
        // Null where a limit of values or of size is passed.
        (byte[] Content, string? Expected)[] cases =
        [
            (numbers, null), (skipped, "mobs=1"), (vectors, "mobs=1"), (half, "mobs=1"), (emptyStructs, null), (texts, null),
            (long_, "mobs=1"), (escaped, null), (bomb, null), (indexed, "mobs=1"),
        ];
        var reader = new AutomaticReader();
        for (var index = 0; index < cases.Length; index++)
        {
            var (content, expected) = cases[index];
            Assert.True(content.Length <= size, $"Case {index} has {content.Length} bytes.");
            var clock = Stopwatch.StartNew();

            var reading = reader.Read(content);

            Assert.True(clock.Elapsed.TotalSeconds < 2, $"Case {index} took {clock.Elapsed}.");
            Assert.Equal(expected, reading is null ? null : string.Join(", ", reading.Metrics.Select(metric => $"{metric.Key}={metric.Value}")));
        }
    }
}
