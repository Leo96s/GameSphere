#nullable enable

using System;
using System.Buffers.Binary;
using System.Diagnostics;
using System.Linq;
using GameSphere_backend.Features.Saves.Readers;
using Microsoft.Extensions.Options;
using Xunit;
using static GameSphere_backend.Tests.Saves.RedDeadRedemption2Samples;

namespace GameSphere_backend.Tests.Saves;

/// <summary>Tests that measure time run alone, because other tests at the same time would change the result.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TimedTests
{
    public const string Name = "Timed";
}

[Collection(TimedTests.Name)]
public sealed class RedDeadRedemption2SpeedTests
{
    private const string Title = "The Long Road (87.6%) - 01/01/24 00:00:00";

    private static SaveReading Read(byte[] content) =>
        new RedDeadRedemption2Reader(Options.Create(new RedDeadRedemption2Options { Key = KeyText })).Read(content)!;

    [Fact]
    public void Hostile_files_of_8_megabytes_are_handled_quickly()
    {
        // Two details with the same hash would be an ambiguous row.
        var rows = Enumerable.Range(0, 700_000).Select(index => index.ToString()).DistinctBy(detail => Hash(detail)).Take(690_000)
            .Select(detail => Int("skinned", 1, detail)).ToArray();
        var full = Save(Title, [Float("total_progress_made", 87.6f)], rows);
        var random = SaveSamples.RedDeadRedemption2(Title, SaveReaderCatalog.MaxBytes - 0x110);
        new Random(1).NextBytes(random.AsSpan(0x110));
        var sections = Save(Title, [Float("total_progress_made", 87.6f)], rows, beforeSum: plain =>
        {
            for (var offset = PsinStart; offset + 8 <= plain.Length; offset += 8)
            {
                "JUNK"u8.CopyTo(plain.AsSpan(offset));
                BinaryPrimitives.WriteUInt32BigEndian(plain.AsSpan(offset + 4), 8);
            }

            "PSIN"u8.CopyTo(plain.AsSpan(PsinStart));
        });
        Assert.InRange(full.Length, SaveReaderCatalog.MaxBytes - 200_000, SaveReaderCatalog.MaxBytes);

        foreach (var content in new[] { full, random, sections })
        {
            // The best of three, because the first one includes the compilation of the code.
            var best = TimeSpan.MaxValue;
            for (var attempt = 0; attempt < 3; attempt++)
            {
                var clock = Stopwatch.StartNew();
                var reading = Read(content);
                best = clock.Elapsed < best ? clock.Elapsed : best;

                Assert.Equal(87, reading.Metrics["completion"]);
            }

            Assert.True(best.TotalSeconds < 1, $"Took {best}.");
        }

        Assert.Equal(690_000, Read(full).Metrics["rdr2Skinned"]);
    }
}
