using System.Buffers;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>
/// Sections and lines such as "name=value" or "name: value". Every line must be one of these or a comment, so that
/// other text is not taken for this format.
/// </summary>
internal sealed class IniFormat : ISaveFormat
{
    private static readonly SearchValues<char> NotInNames = SearchValues.Create("\"'{}<>(),;=:");

    public IReadOnlyList<NamedNumber>? Read(ReadOnlyMemory<byte> content, ReadBudget budget)
    {
        if (SaveText.Decode(SaveText.WithoutMark(content).Span) is not { } text)
        {
            return null;
        }

        var numbers = new List<NamedNumber>();
        string? section = null;
        var refused = false;
        var refusesMarks = false;
        var atTop = true;
        var values = 0;
        var lines = 0;
        var entries = 0;
        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            if ((++lines & 1023) == 0)
            {
                budget.CheckTime();
            }

            var line = raw.Trim();
            if (line.IsEmpty || line[0] is ';' or '#' || line.StartsWith("//"))
            {
                continue;
            }

            if (line[0] == '[')
            {
                if (line[^1] != ']' || !IsName(line[1..^1]))
                {
                    return null;
                }

                section = line[1..^1].Trim().ToString();
                refused = CounterVocabulary.Refuses(section);
                refusesMarks = StoryVocabulary.RefusesLevel(section);
                atTop = RecordVocabulary.IsContainer(section);
                continue;
            }

            var separator = line.IndexOfAny('=', ':');
            if (separator <= 0 || !IsName(line[..separator]))
            {
                return null;
            }

            budget.Values(++values);
            entries++;
            if (refused)
            {
                continue;
            }

            var value = line[(separator + 1)..].Trim().Trim('"');
            if (SaveText.TryNumber(line[(separator + 1)..], out var number))
            {
                numbers.Add(new NamedNumber(section, line[..separator].Trim().ToString(), number, atTop));
            }
            else if (value is "true" or "True" && !refusesMarks)
            {
                numbers.Add(new NamedNumber(section, line[..separator].Trim().ToString(), 0, atTop, IsTrue: true));
            }
            else if (atTop && StoryVocabulary.IsFurthestChapter(line[..separator].Trim().ToString()))
            {
                numbers.Add(new NamedNumber(section, line[..separator].Trim().ToString(), 0, AtTop: true, Text: value.ToString()));
            }
        }

        return entries == 0 ? null : numbers;
    }

    public bool MayStart(ReadOnlySpan<byte> start)
    {
        // The last line can be cut.
        var end = start.LastIndexOf((byte)'\n');
        if (end < 0)
        {
            // Only one line: without the bytes of a character that can be cut at the end.
            end = start.Length;
            while (end > 0 && start[end - 1] >= 0x80)
            {
                end--;
            }
        }

        if (SaveText.Decode(start[..end]) is not { } text)
        {
            return false;
        }

        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var line = raw.Trim();
            if (line.IsEmpty || line[0] is ';' or '#' || line.StartsWith("//"))
            {
                continue;
            }

            var separator = line.IndexOfAny('=', ':');
            if (line[0] == '[' ? line[^1] != ']' || !IsName(line[1..^1]) : separator <= 0 || !IsName(line[..separator]))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsName(ReadOnlySpan<char> name) => !name.IsWhiteSpace() && !name.ContainsAny(NotInNames);
}
