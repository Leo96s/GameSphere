namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>
/// Guesses a XOR with a repeated key of 1 to 16 bytes, from how often each character appears in text. The key is
/// estimated and checked on a small sample, and a guess only counts if the whole result gives a measure.
/// </summary>
internal static class RepeatedXor
{
    private const int MaxKeyLength = 16;
    private const int SampleLength = 4096;
    private const int NotText = int.MinValue;
    private const int PairScore = 30;
    private const int MaxPasses = 4;

    // The usual first characters, which give the first bytes of the key exactly.
    private static readonly byte[][] Openings =
        [[], "<?xml version=\"1.0\""u8.ToArray(), "{\""u8.ToArray(), "{\r\n  \""u8.ToArray(), "{\n  \""u8.ToArray(), "["u8.ToArray()];

    // Of each letter from a to z, in thousandths.
    private static readonly int[] LetterFrequencies =
        [82, 15, 28, 43, 127, 22, 20, 61, 70, 2, 8, 40, 24, 67, 75, 19, 1, 60, 63, 91, 28, 10, 24, 2, 20, 1];

    // Common neighbours in JSON, XML and INI, where "a" stands for a lower case letter, "A" for an upper case one and "0" for a digit.
    private static readonly bool[] CommonPairs = Pairs(
        "aa", "Aa", "a\"", "\"a", "\":", ": ", ", ", ",\"", ",\n", "\n\"", "\n ", "  ", " \"", "<a", "a>", "/a", "=\"", "\" ", "\",",
        "00", "0,", "0\n", "0}", "0<", ">0", "a=", "=0", ":0", " 0", "{\"", "\"}", "[{", "},", "\n<", ">\n", "a:", " =", "= ", "a ",
        " a", "><", "</", "{\n", "\n}", "[\n", "\n[", "a]", "[a", " {", "{ ", " }", "} ", " [", "] ", "\"]", "}\n", "]\n");

    private static readonly int[] Scores = Enumerable.Range(0, 256).Select(value => Score((byte)value)).ToArray();

    /// <param name="mayBeText">Whether the start of the content, once decoded, is worth decoding the rest.</param>
    /// <returns>Each guess of the content. All use the same memory, so one is gone when the next comes.</returns>
    public static IEnumerable<ReadOnlyMemory<byte>> Candidates(ReadOnlyMemory<byte> content, Func<byte[], bool> mayBeText, ReadBudget budget)
    {
        var sample = new byte[Math.Min(content.Length, SampleLength)];
        byte[]? result = null;
        var tried = new HashSet<string>();
        for (var length = 1; length <= MaxKeyLength && content.Length >= 2 * length; length++)
        {
            budget.CheckTime();
            if (Estimate(content.Span[..sample.Length], length, budget) is not { } estimate)
            {
                continue;
            }

            foreach (var opening in Openings)
            {
                var key = estimate.ToArray();
                for (var index = 0; index < Math.Min(Math.Min(opening.Length, length), content.Length); index++)
                {
                    key[index] = (byte)(content.Span[index] ^ opening[index]);
                }

                key = Shortest(key);
                // A key of zeros is the content itself.
                if (key.AsSpan().ContainsAnyExcept((byte)0) && tried.Add(Convert.ToHexString(key)))
                {
                    budget.CheckTime();
                    Apply(content.Span[..sample.Length], key, sample);
                    if (mayBeText(sample))
                    {
                        result ??= new byte[content.Length];
                        Apply(content.Span, key, result);
                        yield return result;
                    }
                }
            }
        }
    }

    /// <returns>For each position of the key, the byte that makes the most likely text, or null when none makes text.</returns>
    private static byte[]? Estimate(ReadOnlySpan<byte> sample, int length, ReadBudget budget)
    {
        var key = new byte[length];
        var options = new List<(byte Value, long Score)>[length];
        Span<int> counts = stackalloc int[256];
        for (var position = 0; position < length; position++)
        {
            counts.Clear();
            for (var index = position; index < sample.Length; index += length)
            {
                counts[sample[index]]++;
            }

            options[position] = [];
            var best = long.MinValue;
            for (var candidate = 0; candidate < 256; candidate++)
            {
                long total = 0;
                for (var value = 0; value < 256; value++)
                {
                    if (counts[value] == 0)
                    {
                        continue;
                    }

                    var score = Scores[value ^ candidate];
                    if (score == NotText)
                    {
                        total = long.MinValue;
                        break;
                    }

                    total += (long)score * counts[value];
                }

                if (total == long.MinValue)
                {
                    continue;
                }

                options[position].Add(((byte)candidate, total));
                if (total > best)
                {
                    best = total;
                    key[position] = (byte)candidate;
                }
            }

            if (best == long.MinValue)
            {
                return null;
            }
        }

        Refine(sample, key, options, budget);
        return key;
    }

    /// <summary>
    /// A short save has few characters for each position of the key, so the characters next to each other decide
    /// between the likely bytes.
    /// </summary>
    private static void Refine(ReadOnlySpan<byte> sample, byte[] key, List<(byte Value, long Score)>[] options, ReadBudget budget)
    {
        var changed = true;
        for (var pass = 0; pass < MaxPasses && changed; pass++)
        {
            changed = false;
            for (var position = 0; position < key.Length; position++)
            {
                budget.CheckTime();
                var best = long.MinValue;
                var chosen = key[position];
                foreach (var (value, score) in options[position])
                {
                    var total = score;
                    for (var index = position; index < sample.Length; index += key.Length)
                    {
                        var character = (byte)(sample[index] ^ value);
                        if (index > 0 && IsCommonPair((byte)(sample[index - 1] ^ key[(index - 1) % key.Length]), character))
                        {
                            total += PairScore;
                        }

                        if (index + 1 < sample.Length && IsCommonPair(character, (byte)(sample[index + 1] ^ key[(index + 1) % key.Length])))
                        {
                            total += PairScore;
                        }
                    }

                    if (total > best)
                    {
                        best = total;
                        chosen = value;
                    }
                }

                changed |= chosen != key[position];
                key[position] = chosen;
            }
        }
    }

    private static bool IsCommonPair(byte first, byte second) => CommonPairs[(Kind(first) << 8) | Kind(second)];

    // Lower case letters, upper case letters and digits each count as one character.
    private static byte Kind(byte value) => value switch
    {
        >= (byte)'a' and <= (byte)'z' => (byte)'a',
        >= (byte)'A' and <= (byte)'Z' => (byte)'A',
        >= (byte)'0' and <= (byte)'9' => (byte)'0',
        _ => value,
    };

    private static bool[] Pairs(params string[] pairs)
    {
        var table = new bool[256 * 256];
        foreach (var pair in pairs)
        {
            table[(pair[0] << 8) | pair[1]] = true;
        }

        return table;
    }

    /// <returns>The key without repetitions, since "abab" is the same as "ab".</returns>
    private static byte[] Shortest(byte[] key)
    {
        for (var length = 1; length < key.Length; length++)
        {
            if (key.Length % length == 0 && key.AsSpan(length).SequenceEqual(key.AsSpan(0, key.Length - length)))
            {
                return key[..length];
            }
        }

        return key;
    }

    private static void Apply(ReadOnlySpan<byte> content, byte[] key, byte[] result)
    {
        for (var index = 0; index < content.Length; index++)
        {
            result[index] = (byte)(content[index] ^ key[index % key.Length]);
        }
    }

    private static int Score(byte value) => value switch
    {
        // The most used letters of English and of the names of saves score higher.
        >= (byte)'a' and <= (byte)'z' => 60 + (LetterFrequencies[value - 'a'] * 40 / 127),
        (byte)' ' or (byte)'"' => 100,
        (byte)':' or (byte)',' or (byte)'=' or (byte)'\n' or (byte)'<' or (byte)'>' or (byte)'/' => 60,
        >= (byte)'0' and <= (byte)'9' => 55,
        >= (byte)'A' and <= (byte)'Z' => 45,
        (byte)'{' or (byte)'}' or (byte)'[' or (byte)']' or (byte)'_' or (byte)'.' or (byte)'-' or (byte)'\r' or (byte)'\t' => 40,
        >= 0x20 and < 0x7F => 5,
        // Part of a character outside ASCII.
        >= 0x80 => -40,
        _ => NotText,
    };
}
