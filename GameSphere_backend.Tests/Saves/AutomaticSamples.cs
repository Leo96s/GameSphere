#nullable enable

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace GameSphere_backend.Tests.Saves;

/// <summary>The same invented progress in each format, and the layers that can wrap it.</summary>
internal static class AutomaticSamples
{
    public const string PlayerName = "Zyxqua";

    public const string Json = """
        {
          "profile": { "name": "Zyxqua" },
          "stats": {
            "totalKills": 120, "bossKills": 4, "deaths": 7, "jumps": 300, "itemsCollected": 55,
            "coinsEarned": 900, "chestsOpened": 12, "missionsCompleted": 9, "distanceWalkedKm": 14.8,
            "completionPercentage": 63.5, "playTime": 4000, "gold": 150, "maxKills": 999
          }
        }
        """;

    public const string Xml = """
        <?xml version="1.0" encoding="utf-8"?>
        <save>
          <profile name="Zyxqua"/>
          <stats totalKills="120" deaths="7" gold="150">
            <bossKills>4</bossKills>
            <stat name="jumps" value="300"/>
            <stat name="itemsCollected">55</stat>
            <entry><name>coinsEarned</name><value>900</value></entry>
            <dict><key>chestsOpened</key><integer>12</integer></dict>
            <missionsCompleted>9</missionsCompleted>
            <distanceWalkedKm>14.8</distanceWalkedKm>
            <completionPercentage>63.5</completionPercentage>
            <playTime>4000</playTime>
            <maxKills>999</maxKills>
          </stats>
        </save>
        """;

    public const string Ini = """
        ; invented
        [profile]
        name=Zyxqua

        [stats]
        totalKills=120
        bossKills = 4
        deaths: 7
        jumps=300
        itemsCollected=55
        coinsEarned=900
        chestsOpened=12
        missionsCompleted=9
        distanceWalkedKm=14.8
        completionPercentage=63.5
        playTime=4000
        gold=150
        maxKills=999
        """;

    /// <summary>Ten counters.</summary>
    public static readonly (string Key, long Value)[] Expected =
    [
        ("mobs", 120), ("auto:kills:boss", 4), ("deaths", 7), ("jumps", 300), ("auto:items", 55),
        ("auto:coins", 900), ("auto:chests", 12), ("auto:missions", 9), ("auto:walked", 14), ("completion", 63),
    ];

    public static byte[] Utf8(string text) => Encoding.UTF8.GetBytes(text);

    public static byte[] Gzip(byte[] content) => Compress(content, output => new GZipStream(output, CompressionLevel.Optimal));

    public static byte[] Zlib(byte[] content) => Compress(content, output => new ZLibStream(output, CompressionLevel.Optimal));

    public static byte[] Base64(byte[] content) => Utf8(Convert.ToBase64String(content));

    public static byte[] Utf16(byte[] content, bool bigEndian = false, bool mark = true)
    {
        var encoding = new UnicodeEncoding(bigEndian, mark);
        return [.. encoding.GetPreamble(), .. encoding.GetBytes(Encoding.UTF8.GetString(content))];
    }

    public static byte[] Xor(byte[] content, string key) =>
        content.Select((value, index) => (byte)(value ^ key[index % key.Length])).ToArray();

    private static byte[] Compress(byte[] content, Func<Stream, Stream> wrap)
    {
        using var output = new MemoryStream();
        using (var compressed = wrap(output))
        {
            compressed.Write(content);
        }

        return output.ToArray();
    }
}
