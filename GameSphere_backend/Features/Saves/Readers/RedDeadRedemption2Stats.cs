using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace GameSphere_backend.Features.Saves.Readers;

/// <summary>
/// The statistics inside a save of Red Dead Redemption 2, after its header. All numbers are big-endian. The content
/// comes from the user, so every size and offset is checked before it is used, and nothing is read unless the
/// signature, the checksum, both tables and the completion of the title all match.
/// </summary>
internal static class RedDeadRedemption2Stats
{
    private const int Block = 16;
    private const int CodeStart = 0xB0;
    private const int SectionsStart = 0xC0;
    private const int SectionHeader = 8;
    private const int MaxSections = 64;
    private const int ChecksumLength = 20;
    private const uint ChecksumSeed = 0x3FAC7125;
    private const int MapCount = 0x10;
    private const int MapEntries = 0x18;
    private const int MapEntry = 16;
    private const int Row = 12;
    private const uint SingleTable = 0x21D25675;
    private const uint DetailTable = 0x83125968;
    private const int MaxValue = 1_000_000_000;
    private const double CompletionTolerance = 0.11;
    private const double PoundsPerKilogram = 2.20462;
    private const double MetresPerKilometre = 1000;

    /// <param name="Details">The details that are added up, or null to add up every detail of the name.</param>
    private sealed record Measure(string Key, uint Name, uint[]? Details, bool IsFloat = false, double Divisor = 1);

    private static readonly uint ProgressName = Hash("total_progress_made");

    private static readonly Measure[] Measures =
    [
        Single(SaveMetricKeys.Rdr2Kills, "kills"),
        Single(SaveMetricKeys.Rdr2Headshots, "headshots"),
        Single(SaveMetricKeys.Rdr2Hits, "hits"),
        Single(SaveMetricKeys.Rdr2Disarms, "disarms"),
        Single(SaveMetricKeys.Rdr2Hatshots, "hatshots"),
        Single(SaveMetricKeys.Rdr2Executions, "executions"),
        Single(SaveMetricKeys.Rdr2MeleeHits, "unarmed_ped_hits"),
        Single(SaveMetricKeys.Rdr2Counters, "melee_counters"),
        Single(SaveMetricKeys.Rdr2Throws, "throws"),
        Single(SaveMetricKeys.Rdr2FurthestKill, "furthest_kill") with { IsFloat = true },
        Single(SaveMetricKeys.Rdr2DeadEye, "special_ability_active_num"),
        Single(SaveMetricKeys.Rdr2Lassoed, "times_lassoed"),
        Single(SaveMetricKeys.Rdr2Hogtied, "times_hogtied"),
        Sum(SaveMetricKeys.Rdr2Skinned, "skinned"),
        Sum(SaveMetricKeys.Rdr2Tracked, "tracked"),
        Single(SaveMetricKeys.Rdr2Fish, "fish_caught"),
        Single(SaveMetricKeys.Rdr2FishWeight, "total_lbs_of_fish_caught") with { IsFloat = true, Divisor = PoundsPerKilogram },
        Sum(SaveMetricKeys.Rdr2Plants, "pick"),
        Sum(SaveMetricKeys.Rdr2Crafted, "made"),
        Single(SaveMetricKeys.Rdr2Provisions, "provision_items_used"),
        Single(SaveMetricKeys.Rdr2Medicine, "medicine_items_used"),
        Distance(SaveMetricKeys.Rdr2Ridden, "mount"),
        Distance(SaveMetricKeys.Rdr2Walked, "walking", "running", "sprinting"),
        new(SaveMetricKeys.Rdr2Looted, Hash("looted"), [Hash("humans")]),
        Single(SaveMetricKeys.Rdr2Ambushes, "gang_ambush_encountered"),
        Single(SaveMetricKeys.Rdr2UniqueEncounters, "unique_beats_completed"),
        Single(SaveMetricKeys.Rdr2Freefalls, "survived_freefalls"),
        Single(SaveMetricKeys.Rdr2Shacks, "shack_found"),
    ];

    private static readonly HashSet<uint> Names = [ProgressName, .. Measures.Select(measure => measure.Name)];

    /// <param name="encrypted">What follows the header, in whole blocks.</param>
    /// <param name="completion">The percentage of the title.</param>
    /// <param name="wrongKey">The first block does not have the signature, so the key is not the one of the save.</param>
    /// <returns>The measures that the save has, or null when it cannot be trusted or the key is not its key.</returns>
    public static IReadOnlyList<(string Key, long? Value)>? Read(
        ReadOnlySpan<byte> encrypted, byte[] key, decimal completion, out bool wrongKey)
    {
        using var aes = Aes.Create();
        aes.Key = key;
        wrongKey = !Decrypt(aes, encrypted, 0, Block).StartsWith("RSAV"u8);
        if (wrongKey || encrypted.Length < SectionsStart + Block || !HasSignature(Decrypt(aes, encrypted, 0, SectionsStart + Block))
            || FindSections(aes, encrypted) is not var (map, mapSize, checksum))
        {
            return null;
        }

        // Nothing after the checksum is needed.
        var content = Decrypt(aes, encrypted, 0, checksum + ChecksumLength);
        if (!HasValidChecksum(content, checksum)
            || Tables(content, map, mapSize, checksum) is not var (single, detailed)
            || !single.TryGetValue((ProgressName, 0), out var progress)
            || progress is not { } raw
            || !(Math.Abs(BitConverter.UInt32BitsToSingle(raw) - (double)completion) < CompletionTolerance))
        {
            return null;
        }

        var details = detailed.ToLookup(row => row.Key.Name, row => row.Value);
        return Measures.Select(measure => (measure.Key, Value(measure, single, detailed, details))).ToList();
    }

    private static Measure Single(string key, string name) => new(key, Hash(name), [0]);

    private static Measure Sum(string key, string name) => new(key, Hash(name), null);

    private static Measure Distance(string key, params string[] details) =>
        new(key, Hash("dist"), details.Select(detail => Hash(detail)).ToArray(), IsFloat: true, Divisor: MetresPerKilometre);

    /// <summary>ECB is what the format of the game uses; it is not a choice to protect anything.</summary>
    private static Span<byte> Decrypt(Aes aes, ReadOnlySpan<byte> encrypted, int start, int end)
    {
        var first = start - (start % Block);
        var last = (end + Block - 1) / Block * Block;
        return aes.DecryptEcb(encrypted[first..last], PaddingMode.None).AsSpan(start - first);
    }

    private static bool HasSignature(ReadOnlySpan<byte> start) =>
        start[CodeStart..].StartsWith("CODE"u8) && start[SectionsStart..].StartsWith("PSIN"u8);

    /// <returns>Where the map of the tables and the checksum are, or null when the sections do not reach both.</returns>
    private static (int Map, int MapSize, int Checksum)? FindSections(Aes aes, ReadOnlySpan<byte> encrypted)
    {
        (int Start, int Size)? map = null;
        var position = SectionsStart;
        for (var count = 0; count < MaxSections && position <= encrypted.Length - SectionHeader; count++)
        {
            var header = Decrypt(aes, encrypted, position, position + SectionHeader);
            var size = BinaryPrimitives.ReadUInt32BigEndian(header[4..]);
            if (size < SectionHeader || size > encrypted.Length - position)
            {
                return null;
            }

            if (header.StartsWith("CHKS"u8))
            {
                return size == ChecksumLength && map is { } found ? (found.Start, found.Size, position) : null;
            }

            if (header.StartsWith("PMAP"u8))
            {
                if (map is not null)
                {
                    return null;
                }

                map = (position, (int)size);
            }

            position += (int)size;
        }

        return null;
    }

    private static bool HasValidChecksum(Span<byte> content, int checksum)
    {
        var end = checksum + ChecksumLength;
        var fields = content.Slice(checksum + SectionHeader, 8);
        var size = BinaryPrimitives.ReadUInt32BigEndian(fields);
        var sum = BinaryPrimitives.ReadUInt32BigEndian(fields[4..]);
        // It has to cover every section.
        if (size < end - SectionsStart || size > end)
        {
            return false;
        }

        // The size and the sum count as zero.
        fields.Clear();
        return Hash(content.Slice(end - (int)size, (int)size), ChecksumSeed) == sum;
    }

    /// <returns>The rows of both tables, or null when the map does not have each exactly once and whole.</returns>
    private static (Dictionary<(uint Name, uint Detail), uint?> Single, Dictionary<(uint Name, uint Detail), uint?> Detailed)? Tables(
        ReadOnlySpan<byte> content, int map, int mapSize, int checksum)
    {
        if (mapSize < MapEntries)
        {
            return null;
        }

        var count = BinaryPrimitives.ReadUInt16BigEndian(content[(map + MapCount)..]);
        if (MapEntries + (count * MapEntry) > mapSize)
        {
            return null;
        }

        Dictionary<(uint Name, uint Detail), uint?>? single = null;
        Dictionary<(uint Name, uint Detail), uint?>? detailed = null;
        for (var index = 0; index < count; index++)
        {
            var entry = content.Slice(map + MapEntries + (index * MapEntry), MapEntry);
            var type = BinaryPrimitives.ReadUInt32BigEndian(entry);
            if (type != SingleTable && type != DetailTable)
            {
                continue;
            }

            // In 64 bits, so that two large numbers cannot wrap around.
            var start = SectionsStart + (long)BinaryPrimitives.ReadUInt32BigEndian(entry[4..]);
            long size = BinaryPrimitives.ReadUInt32BigEndian(entry[12..]);
            if ((type == SingleTable ? single : detailed) is not null || size % Row != 0 || start + size > checksum)
            {
                return null;
            }

            var rows = Rows(content.Slice((int)start, (int)size));
            if (type == SingleTable)
            {
                single = rows;
            }
            else
            {
                detailed = rows;
            }
        }

        return single is null || detailed is null ? null : (single, detailed);
    }

    /// <returns>The rows of the names that are read. A value is null when its row is repeated.</returns>
    private static Dictionary<(uint Name, uint Detail), uint?> Rows(ReadOnlySpan<byte> table)
    {
        var rows = new Dictionary<(uint Name, uint Detail), uint?>();
        for (var offset = 0; offset < table.Length; offset += Row)
        {
            var name = BinaryPrimitives.ReadUInt32BigEndian(table[offset..]);
            if (Names.Contains(name))
            {
                var pair = (name, BinaryPrimitives.ReadUInt32BigEndian(table[(offset + 4)..]));
                rows[pair] = rows.ContainsKey(pair) ? null : BinaryPrimitives.ReadUInt32BigEndian(table[(offset + 8)..]);
            }
        }

        return rows;
    }

    /// <returns>The value rounded down, or null when it is missing, ambiguous or impossible.</returns>
    private static long? Value(
        Measure measure,
        Dictionary<(uint Name, uint Detail), uint?> single,
        Dictionary<(uint Name, uint Detail), uint?> detailed,
        ILookup<uint, uint?> details)
    {
        var values = new List<uint?>();
        if (measure.Details is null)
        {
            values.AddRange(details[measure.Name]);
        }
        else
        {
            foreach (var detail in measure.Details)
            {
                var inSingle = single.TryGetValue((measure.Name, detail), out var first);
                var inDetailed = detailed.TryGetValue((measure.Name, detail), out var second);
                if (inSingle && inDetailed)
                {
                    return null;
                }

                if (inSingle || inDetailed)
                {
                    values.Add(inSingle ? first : second);
                }
            }
        }

        if (values.Contains(null))
        {
            return null;
        }

        // One impossible detail would make a smaller sum look true.
        var numbers = values.Select(raw => Number(raw!.Value, measure.IsFloat)).ToList();
        if (numbers.Count == 0 || numbers.Contains(null))
        {
            return null;
        }

        var total = numbers.Sum(number => number!.Value);
        return total <= MaxValue ? (long)(total / measure.Divisor) : null;
    }

    /// <returns>The number, or null when it is negative, not a number or absurd.</returns>
    private static double? Number(uint raw, bool isFloat)
    {
        var value = isFloat ? (double)BitConverter.UInt32BitsToSingle(raw) : unchecked((int)raw);
        return value is >= 0 and <= MaxValue ? value : null;
    }

    private static uint Hash(string text) => Hash(Encoding.ASCII.GetBytes(text), 0);

    /// <summary>The hash of the game (Jenkins one-at-a-time), where each byte counts with its sign.</summary>
    private static uint Hash(ReadOnlySpan<byte> bytes, uint seed)
    {
        var hash = seed;
        unchecked
        {
            foreach (var value in bytes)
            {
                hash += (uint)(sbyte)value;
                hash += hash << 10;
                hash ^= hash >> 6;
            }

            hash += hash << 3;
            hash ^= hash >> 11;
            hash += hash << 15;
        }

        return hash;
    }
}
