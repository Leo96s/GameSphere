#nullable enable

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace GameSphere_backend.Tests.Saves;

/// <summary>Invented saves of Red Dead Redemption 2 with statistics, encrypted with an invented key.</summary>
internal static class RedDeadRedemption2Samples
{
    public const uint SingleTable = 0x21D25675;
    public const uint DetailTable = 0x83125968;
    public const int PsinStart = 0xC0;

    public static readonly byte[] Key = Enumerable.Range(0, 32).Select(value => (byte)value).ToArray();

    public static string KeyText => Convert.ToHexString(Key);

    public sealed record Row(string Name, string? Detail, uint Value);

    public static Row Int(string name, int value, string? detail = null) => new(name, detail, unchecked((uint)value));

    public static Row Float(string name, float value, string? detail = null) => new(name, detail, BitConverter.SingleToUInt32Bits(value));

    public static uint Hash(string text, uint seed = 0)
    {
        var hash = seed;
        foreach (var value in Encoding.ASCII.GetBytes(text))
        {
            hash = unchecked(hash + (uint)(sbyte)value);
            hash = unchecked(hash + (hash << 10));
            hash ^= hash >> 6;
        }

        hash = unchecked(hash + (hash << 3));
        hash ^= hash >> 11;
        return unchecked(hash + (hash << 15));
    }

    /// <summary>One invented value for each of the 28 measures, with the completion of the title.</summary>
    public static (Row[] Single, Row[] Detailed) Everything() =>
    (
        [
            Float("total_progress_made", 87.64f),
            Int("headshots", 302), Int("hits", 4003), Int("disarms", 4), Int("hatshots", 5), Int("executions", 6),
            Int("unarmed_ped_hits", 7), Int("melee_counters", 8), Int("throws", 9), Float("furthest_kill", 131.9f),
            Int("special_ability_active_num", 11), Int("times_lassoed", 12), Int("times_hogtied", 13), Int("fish_caught", 16),
            Float("total_lbs_of_fish_caught", 220.5f), Int("provision_items_used", 19), Int("medicine_items_used", 20),
            Int("gang_ambush_encountered", 24), Int("unique_beats_completed", 25), Int("survived_freefalls", 26),
        ],
        [
            Int("kills", 1201), Int("shack_found", 14),
            Int("skinned", 10, "deer"), Int("skinned", 5, "rabbit"),
            Int("tracked", 3, "deer"), Int("tracked", 4, "wolf"),
            Int("pick", 2, "yarrow"), Int("pick", 6, "sage"),
            Int("made", 1, "tonic"), Int("made", 8, "arrow"),
            Float("dist", 12_999.5f, "mount"), Float("dist", 1500.6f, "walking"), Float("dist", 1600.6f, "running"),
            Float("dist", 900f, "sprinting"), Float("dist", 9e6f, "swimming"),
            Int("looted", 450, "humans"), Int("looted", 99, "animals"),
        ]
    );

    public static readonly IReadOnlyDictionary<string, long> EverythingMetrics = new Dictionary<string, long>
    {
        ["completion"] = 87, ["rdr2Kills"] = 1201, ["rdr2Headshots"] = 302, ["rdr2Hits"] = 4003, ["rdr2Disarms"] = 4,
        ["rdr2Hatshots"] = 5, ["rdr2Executions"] = 6, ["rdr2MeleeHits"] = 7, ["rdr2Counters"] = 8, ["rdr2Throws"] = 9,
        ["rdr2FurthestKill"] = 131, ["rdr2DeadEye"] = 11, ["rdr2Lassoed"] = 12, ["rdr2Hogtied"] = 13, ["rdr2Skinned"] = 15,
        ["rdr2Tracked"] = 7, ["rdr2Fish"] = 16, ["rdr2FishWeight"] = 100, ["rdr2Plants"] = 8, ["rdr2Crafted"] = 9,
        ["rdr2Provisions"] = 19, ["rdr2Medicine"] = 20, ["rdr2Ridden"] = 12, ["rdr2Walked"] = 4, ["rdr2Looted"] = 450,
        ["rdr2Ambushes"] = 24, ["rdr2UniqueEncounters"] = 25, ["rdr2Freefalls"] = 26, ["rdr2Shacks"] = 14,
    };

    public static byte[] Full(string percentage = "87.6") => Save($"The Long Road ({percentage}%) - 01/01/24 00:00:00", Everything().Single, Everything().Detailed);

    /// <param name="entries">Changes the entries of the map of tables: type, offset from PSIN and size.</param>
    /// <param name="beforeSum">Changes the content before the checksum is computed.</param>
    /// <param name="afterSum">Changes the content after it.</param>
    public static byte[] Save(
        string title,
        IReadOnlyList<Row> single,
        IReadOnlyList<Row> detailed,
        Func<List<(uint Type, uint Offset, uint Size)>, List<(uint Type, uint Offset, uint Size)>>? entries = null,
        Action<byte[]>? beforeSum = null,
        Action<byte[]>? afterSum = null)
    {
        var tables = new[] { Table(single), Table(detailed) };
        List<(uint Type, uint Offset, uint Size)> map =
        [
            (SingleTable, 8, (uint)tables[0].Length),
            (DetailTable, 8 + (uint)tables[0].Length, (uint)tables[1].Length),
        ];
        map = entries?.Invoke(map) ?? map;

        var pmap = new byte[0x10 + (16 * map.Count)];
        BinaryPrimitives.WriteUInt16BigEndian(pmap.AsSpan(0x10 - 8), (ushort)map.Count);
        for (var index = 0; index < map.Count; index++)
        {
            var entry = pmap.AsSpan(0x18 - 8 + (16 * index));
            BinaryPrimitives.WriteUInt32BigEndian(entry, map[index].Type);
            BinaryPrimitives.WriteUInt32BigEndian(entry[4..], map[index].Offset);
            BinaryPrimitives.WriteUInt32BigEndian(entry[12..], map[index].Size);
        }

        var sections = new List<byte>();
        sections.AddRange(Section("PSIN", [.. tables[0], .. tables[1]]));
        sections.AddRange(Section("PMAP", pmap));
        sections.AddRange(Section("PSCH", new byte[24]));
        sections.AddRange(Section("PSIG", new byte[8]));
        sections.AddRange(Section("CHKS", new byte[12]));
        var end = PsinStart + sections.Count;

        var plain = new byte[(end + 15) / 16 * 16];
        "RSAV"u8.CopyTo(plain);
        "CODE"u8.CopyTo(plain.AsSpan(0xB0));
        sections.CopyTo(plain, PsinStart);
        beforeSum?.Invoke(plain);
        var checksum = plain.AsSpan(end - 12);
        BinaryPrimitives.WriteUInt32BigEndian(checksum, (uint)sections.Count);
        var sum = Sum(plain.AsSpan(PsinStart, sections.Count), end - 12 - PsinStart);
        BinaryPrimitives.WriteUInt32BigEndian(checksum[4..], sum);
        afterSum?.Invoke(plain);
        return Encrypt(title, plain);
    }

    public static byte[] Encrypt(string title, byte[] plain)
    {
        var content = SaveSamples.RedDeadRedemption2(title, plain.Length);
        using var aes = Aes.Create();
        aes.Key = Key;
        aes.EncryptEcb(plain, PaddingMode.None).CopyTo(content, 0x110);
        return content;
    }

    // The size and the sum count as zero.
    private static uint Sum(ReadOnlySpan<byte> region, int fields)
    {
        var bytes = region.ToArray();
        bytes.AsSpan(fields, 8).Clear();
        var hash = 0x3FAC7125u;
        foreach (var value in bytes)
        {
            hash = unchecked(hash + (uint)(sbyte)value);
            hash = unchecked(hash + (hash << 10));
            hash ^= hash >> 6;
        }

        hash = unchecked(hash + (hash << 3));
        hash ^= hash >> 11;
        return unchecked(hash + (hash << 15));
    }

    private static byte[] Table(IReadOnlyList<Row> rows)
    {
        var table = new byte[12 * rows.Count];
        for (var index = 0; index < rows.Count; index++)
        {
            var row = table.AsSpan(12 * index);
            BinaryPrimitives.WriteUInt32BigEndian(row, Hash(rows[index].Name));
            BinaryPrimitives.WriteUInt32BigEndian(row[4..], rows[index].Detail is { } detail ? Hash(detail) : 0);
            BinaryPrimitives.WriteUInt32BigEndian(row[8..], rows[index].Value);
        }

        return table;
    }

    private static byte[] Section(string tag, byte[] body)
    {
        var section = new byte[8 + body.Length];
        Encoding.ASCII.GetBytes(tag, section);
        BinaryPrimitives.WriteUInt32BigEndian(section.AsSpan(4), (uint)section.Length);
        body.CopyTo(section, 8);
        return section;
    }
}
