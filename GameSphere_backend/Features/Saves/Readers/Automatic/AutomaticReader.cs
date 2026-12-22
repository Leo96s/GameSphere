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

    private static readonly ISaveFormat[] Formats = [new JsonFormat(), new XmlFormat(), new IniFormat()];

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

    public SaveReading? Read(ReadOnlyMemory<byte> content)
    {
        _turns.Wait();
        try
        {
            // The deadline starts after the wait.
            var budget = new ReadBudget(_timeLimit);
            var metrics = Find(content, 0, budget);
            return metrics is null || metrics.Count == 0 ? null : new SaveReading(Id, null, metrics);
        }
        catch (ReadLimitException)
        {
            return null;
        }
        finally
        {
            _turns.Release();
        }
    }

    /// <returns>The measures of the first way to interpret the content, or null when there is none.</returns>
    private static Dictionary<string, long>? Find(ReadOnlyMemory<byte> content, int layers, ReadBudget budget)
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
                if (Interpret(decoded, budget) is { Count: > 0 } found)
                {
                    budget.Produced(decoded.Length);
                    return found;
                }
            }
        }

        return null;
    }

    /// <returns>The measures of the content as text, or null when it is of no format.</returns>
    private static Dictionary<string, long>? Interpret(ReadOnlyMemory<byte> content, ReadBudget budget)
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

    private static Dictionary<string, long> Measures(IReadOnlyList<NamedNumber> numbers, ReadBudget budget)
    {
        // Null for a measure with different values: progress is never guessed.
        var found = new Dictionary<string, long?>();
        var withoutTotal = new Dictionary<string, long?>();
        var seen = 0;
        foreach (var (parent, name, value) in numbers)
        {
            if ((++seen & 1023) == 0)
            {
                budget.CheckTime();
            }

            if (value is not (>= 0 and <= MaxValue) || CounterVocabulary.Measure(parent, name, value) is not { } measure)
            {
                continue;
            }

            var measures = measure.OnlyWithoutTotal ? withoutTotal : found;
            measures[measure.Key] = !measures.TryGetValue(measure.Key, out var other) || other == measure.Value ? measure.Value : null;
        }

        // A total counts over them, also when its own values make it ambiguous.
        foreach (var (key, value) in withoutTotal)
        {
            found.TryAdd(key, value);
        }

        return found.Where(measure => measure.Value is not null)
            .OrderBy(measure => CounterVocabulary.OrderOf(measure.Key))
            .ToDictionary(measure => measure.Key, measure => measure.Value!.Value);
    }
}
