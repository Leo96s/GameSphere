#nullable enable

using System;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using Xunit;
using static GameSphere_backend.Tests.Saves.AutomaticSamples;

namespace GameSphere_backend.Tests.Saves;

[Collection(TimedTests.Name)]
public sealed class AutomaticReaderSpeedTests
{
    [Fact]
    public void Hostile_files_are_handled_in_less_than_2_seconds()
    {
        const int size = SaveReaderCatalog.MaxBytes;
        // 64 MB when decompressed, more than the limit.
        var bomb = Gzip(new byte[64 * 1024 * 1024]);
        var textBomb = Zlib(Utf8("kills=1\n" + new string('\n', 40 * 1024 * 1024)));
        var values = Utf8("{\"kills\":1,\"x\":[" + string.Join(',', Enumerable.Repeat("0", 1_000_000)) + "]}");
        var lines = Utf8(string.Concat(Enumerable.Repeat("kills=1\n", size / 8)));
        var elements = Utf8("<a><kills>1</kills>" + string.Concat(Enumerable.Repeat("<b/>", (size / 4) - 10)) + "</a>");
        var text = Utf8(new string('a', size));
        var cutText = Xor(Utf8("{\"kills\":1,\"x\":\"" + new string('a', size - 100)), "Zr9!qLm2");
        var letters = new byte[size];
        var random = new Random(3);
        for (var index = 0; index < size; index++)
        {
            letters[index] = (byte)('a' + random.Next(26));
        }

        var cases = new[] { bomb, textBomb, values, lines, elements, text, cutText, letters };
        var reader = new AutomaticReader();
        foreach (var content in cases)
        {
            Assert.True(content.Length <= size);
            var clock = Stopwatch.StartNew();

            Assert.Null(reader.Read(content));

            Assert.True(clock.Elapsed.TotalSeconds < 2, $"Case {Array.IndexOf(cases, content)} took {clock.Elapsed}.");
        }
    }

    [Fact]
    public void Heavy_structures_are_handled_in_less_than_2_seconds()
    {
        const int size = SaveReaderCatalog.MaxBytes;
        var attributes = Utf8("<a " + string.Join(' ', Enumerable.Range(0, 600_000).Select(index => $"a{index}=\"1\"")) + "/>");
        var namespaces = Utf8("<a " + string.Join(' ', Enumerable.Range(0, 300_000).Select(index => $"xmlns:n{index}=\"u\"")) + "/>");
        var comments = Xor(Utf8("kills=1\n" + string.Concat(Enumerable.Repeat("; a b c\n", (size / 8) - 2))), "Zr9!qLm2");
        var sections = Utf8(string.Concat(Enumerable.Repeat("[a]\n", size / 4)));
        var nested = Gzip(Gzip(Utf8("kills=1\n;" + new string('a', 17 * 1024 * 1024))));
        var number = Utf8("kills=" + new string('9', size - 10));
        var cases = new[] { attributes, namespaces, comments, sections, nested, number };
        var reader = new AutomaticReader();
        for (var index = 0; index < cases.Length; index++)
        {
            Assert.True(cases[index].Length <= size, $"Case {index} has {cases[index].Length} bytes.");
            var clock = Stopwatch.StartNew();

            reader.Read(cases[index]);

            Assert.True(clock.Elapsed.TotalSeconds < 2, $"Case {index} took {clock.Elapsed}.");
        }
    }

    [Fact]
    public void One_element_with_millions_of_attributes_is_stopped_in_time()
    {
        var content = new StringBuilder("<a");
        for (var index = 0; content.Length < 31 * 1024 * 1024; index++)
        {
            content.Append(" a").Append(index).Append("=\"1\"");
        }

        var compressed = Gzip(Utf8(content.Append("/>").ToString()));
        Assert.True(compressed.Length <= SaveReaderCatalog.MaxBytes);
        var reader = new AutomaticReader();
        var clock = Stopwatch.StartNew();

        Assert.Null(reader.Read(compressed));

        Assert.True(clock.Elapsed.TotalSeconds < 2, $"Took {clock.Elapsed}.");
    }

    [Fact]
    public void Limits_of_depth_values_and_decompressed_size_are_those_of_the_plan()
    {
        // Here and not with the other limits, because a slow machine would pass the time limit first.
        var reader = new AutomaticReader();
        static byte[] Deep(int levels) => Utf8(string.Concat(Enumerable.Repeat("{\"a\":", levels - 1)) + "{\"kills\":1}" + new string('}', levels - 1));
        static byte[] DeepXml(int levels) => Utf8(string.Concat(Enumerable.Repeat("<a>", levels - 1)) + "<kills>1</kills>" + string.Concat(Enumerable.Repeat("</a>", levels - 1)));
        static byte[] Many(int lines) => Utf8(string.Concat(Enumerable.Repeat("kills=1\n", lines)));
        static byte[] Large(int megabytes) => Gzip(Utf8("kills=1\n;" + new string('a', megabytes * 1024 * 1024)));

        Assert.NotNull(reader.Read(Deep(64)));
        Assert.Null(reader.Read(Deep(65)));
        Assert.NotNull(reader.Read(DeepXml(64)));
        Assert.Null(reader.Read(DeepXml(65)));
        Assert.NotNull(reader.Read(Many(200_000)));
        Assert.Null(reader.Read(Many(200_001)));
        Assert.NotNull(reader.Read(Large(8)));
        Assert.Null(reader.Read(Large(33)));
        // 17 MB out of each of two layers, more than the limit only when added: the inner one does not compress.
        var stored = new MemoryStream();
        using (var gzip = new GZipStream(stored, CompressionLevel.NoCompression, leaveOpen: true))
        {
            gzip.Write(Utf8("kills=1\n;" + new string('a', 17 * 1024 * 1024)));
        }

        Assert.Null(reader.Read(Gzip(stored.ToArray())));
    }
}
