namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>
/// Last attempt for saves of games without their own reader: removes up to three layers, interprets the text and keeps
/// only the counters with a clear name. No name of the save leaves this reader, only keys of the dictionary.
/// </summary>
public sealed class AutomaticReader : ISaveReader
{
    public const string Id = "auto";
    private const int MaxLayers = 3;
    private const double MaxValue = 1_000_000_000_000;

    private static readonly ISaveFormat[] Formats = [new UnrealFormat(), new JsonFormat(), new LooseJsonFormat(), new XmlFormat(), new IniFormat()];

    // Below the 2 seconds of the limit, to leave room for the work between two checks.
    private static readonly TimeSpan DefaultTimeLimit = TimeSpan.FromMilliseconds(1500);

    private const int MaxReadingsAtOnce = 2;

    private readonly TimeSpan _timeLimit;
    private readonly SemaphoreSlim _turns = new(MaxReadingsAtOnce);

    public AutomaticReader()
        : this(DefaultTimeLimit)
    {
    }

    /// <param name="timeLimit">The most one reading takes, without the wait for its turn.</param>
    public AutomaticReader(TimeSpan timeLimit) => _timeLimit = timeLimit;

    public string? GameId => null;

    public SaveReading? Read(ReadOnlyMemory<byte> content) => ReadWithReason(content).Reading;

    /// <summary>Why a save that has no reading has none.</summary>
    public string WhyUnread(ReadOnlyMemory<byte> content) => ReadWithReason(content).Unread ?? UnreadReason.Nothing;

    /// <summary>One reading gives both. Without certainty about the reason, the format is unknown.</summary>
    public (SaveReading? Reading, string? Unread) ReadWithReason(ReadOnlyMemory<byte> content)
    {
        _turns.Wait();
        try
        {
            // The deadline starts after the wait.
            var budget = new ReadBudget(_timeLimit);
            if (Find(content, 0, budget) is { } found)
            {
                return found.IsEmpty
                    ? (null, UnreadReason.Nothing)
                    : (new SaveReading(Id, null, found.Metrics, Chapter: found.Chapter), null);
            }

            // Only when no layer could be opened: what is inside an opened one is of an unknown format.
            var isRandom = !SaveUnwrapper.Layers(content, budget).Any() && LooksRandom(content.Span);
            return (null, isRandom ? UnreadReason.Encrypted : UnreadReason.Unknown);
        }
        catch (ReadLimitException)
        {
            return (null, UnreadReason.Limit);
        }
        finally
        {
            _turns.Release();
        }
    }

    /// <summary>Encrypted and compressed bytes use every value about as often.</summary>
    private static bool LooksRandom(ReadOnlySpan<byte> content)
    {
        var sample = content[..Math.Min(content.Length, 64 * 1024)];
        if (sample.Length < 512)
        {
            return false;
        }

        Span<int> counts = stackalloc int[256];
        foreach (var value in sample)
        {
            counts[value]++;
        }

        var entropy = 0.0;
        foreach (var count in counts)
        {
            if (count > 0)
            {
                var share = (double)count / sample.Length;
                entropy -= share * Math.Log2(share);
            }
        }

        return entropy > 7.5 - (sample.Length < 2048 ? 0.5 : 0);
    }

    /// <returns>The measures of the first way to interpret the content, or null when there is none.</returns>
    private static Found? Find(ReadOnlyMemory<byte> content, int layers, ReadBudget budget)
    {
        budget.CheckTime();
        if (layers < MaxLayers)
        {
            foreach (var inside in SaveUnwrapper.Layers(content, budget))
            {
                if (Find(inside, layers + 1, budget) is { } found)
                {
                    return found;
                }
            }
        }

        if (Interpret(content, budget) is { } measures)
        {
            return measures;
        }

        if (layers < MaxLayers)
        {
            // A XOR is the last layer: around another one it is left out. A guess without measures is a wrong one.
            foreach (var decoded in RepeatedXor.Candidates(content, MayBeText, budget))
            {
                if (Interpret(decoded, budget) is { IsEmpty: false } found)
                {
                    budget.Produced(decoded.Length);
                    return found;
                }
            }
        }

        return null;
    }

    /// <returns>The measures of the content as text, or null when it is of no format.</returns>
    private static Found? Interpret(ReadOnlyMemory<byte> content, ReadBudget budget)
    {
        foreach (var format in Formats)
        {
            budget.CheckTime();
            if (format.Read(content, budget) is { } numbers)
            {
                return Measures(numbers, budget);
            }
        }

        return null;
    }

    private static bool MayBeText(byte[] sample)
    {
        var start = SaveText.WithoutMark(sample).Span;
        // Control characters are never part of a text.
        foreach (var value in start)
        {
            if (value < 0x20 && value is not ((byte)'\t' or (byte)'\r' or (byte)'\n'))
            {
                return false;
            }
        }

        foreach (var format in Formats)
        {
            if (format.MayStart(start))
            {
                return true;
            }
        }

        return false;
    }

    private static Found Measures(IReadOnlyList<NamedNumber> numbers, ReadBudget budget)
    {
        // For each measure, the values of the clearest names. Null when they differ: progress is never guessed.
        var found = new Dictionary<string, (NameRank Rank, long? Value)>();
        var seen = 0;
        var things = new Dictionary<string, HashSet<string>>();
        var chapters = new HashSet<string>();
        foreach (var number in numbers)
        {
            if ((++seen & 1023) == 0)
            {
                budget.CheckTime();
            }

            if (number.IsTrue)
            {
                if (StoryVocabulary.Mark(number.Name) is var (key, thing))
                {
                    if (!things.TryGetValue(key, out var different))
                    {
                        things[key] = different = [];
                    }

                    different.Add(thing);
                }

                continue;
            }

            if (number.Text is { } text)
            {
                if (StoryVocabulary.Impression(text) is { } impression)
                {
                    chapters.Add(impression);
                }

                continue;
            }

            if (number.Value is not (>= 0 and <= MaxValue) || CounterVocabulary.Measure(number) is not { } measure)
            {
                continue;
            }

            if (!found.TryGetValue(measure.Key, out var other) || measure.Rank < other.Rank)
            {
                found[measure.Key] = (measure.Rank, measure.Value);
            }
            else if (measure.Rank == other.Rank && other.Value != measure.Value)
            {
                found[measure.Key] = (other.Rank, measure.TakesLargest ? Math.Max(other.Value!.Value, measure.Value) : null);
            }
        }

        foreach (var (key, different) in things)
        {
            found[key] = (NameRank.Normal, Math.Min(different.Count, StoryVocabulary.MaxThings));
        }

        // A counter of the save says more than the things that it marks one by one.
        foreach (var key in things.Keys.Where(key => StoryVocabulary.CounterOf(key) is { } counter && found.ContainsKey(counter)).ToList())
        {
            found.Remove(key);
        }

        var metrics = found.Where(measure => measure.Value.Value is not null)
            .OrderBy(measure => CounterVocabulary.OrderOf(measure.Key))
            .ToDictionary(measure => measure.Key, measure => measure.Value.Value!.Value);
        // Two fields that differ say nothing, and a counter of chapters that the save has is what counts.
        return new Found(metrics, chapters.Count == 1 && !metrics.ContainsKey(CounterVocabulary.ChaptersKey) ? chapters.Single() : null);
    }

    private sealed record Found(Dictionary<string, long> Metrics, string? Chapter)
    {
        public bool IsEmpty => Metrics.Count == 0 && Chapter is null;
    }
}
