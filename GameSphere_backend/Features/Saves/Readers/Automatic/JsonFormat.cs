using System.Text.Json;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>Objects, lists and pairs such as name and value. A number between quotes does not count.</summary>
internal sealed class JsonFormat : ISaveFormat
{
    private static readonly string[] NameProperties = ["name", "key", "id", "stat"];
    private static readonly string[] ValueProperties = ["value", "count", "amount"];

    public IReadOnlyList<NamedNumber>? Read(ReadOnlyMemory<byte> content, ReadBudget budget)
    {
        content = SaveText.WithoutMark(content);
        var start = content.Span.IndexOfAnyExcept(" \t\r\n"u8);
        if (start < 0 || content.Span[start] is not ((byte)'{' or (byte)'['))
        {
            return null;
        }

        try
        {
            return Parse(content.Span, budget);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: a string that is not valid UTF-8.
            return null;
        }
    }

    public bool MayStart(ReadOnlySpan<byte> start)
    {
        var first = start.IndexOfAnyExcept(" \t\r\n"u8);
        if (first < 0 || start[first] is not ((byte)'{' or (byte)'['))
        {
            return false;
        }

        try
        {
            // The content goes on after the start, so an unfinished value is not an error.
            var reader = new Utf8JsonReader(start, isFinalBlock: false, new JsonReaderState(new JsonReaderOptions { MaxDepth = ReadBudget.MaxDepth }));
            while (reader.Read())
            {
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    private static List<NamedNumber> Parse(ReadOnlySpan<byte> content, ReadBudget budget)
    {
        var reader = new Utf8JsonReader(content, new JsonReaderOptions { MaxDepth = ReadBudget.MaxDepth });
        var numbers = new List<NamedNumber>();
        var levels = new Stack<Level>();
        string? property = null;
        var values = 0;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.PropertyName)
            {
                property = reader.GetString();
                continue;
            }

            if (reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray)
            {
                var closed = levels.Pop();
                if (!closed.Refused && closed.PairName is not null && closed.PairValue is { } pair)
                {
                    numbers.Add(new NamedNumber(closed.Name, closed.PairName, pair));
                }

                continue;
            }

            budget.Values(++values);
            var level = levels.Count > 0 ? levels.Peek() : null;
            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                case JsonTokenType.StartArray:
                    // The items of a list have the name of the list.
                    var name = property ?? level?.Name;
                    levels.Push(new Level(name, level?.Refused == true || (name is not null && CounterVocabulary.Refuses(name))));
                    break;
                case JsonTokenType.String when level is not null && property is not null:
                    var priority = Index(NameProperties, property);
                    if (priority >= 0 && priority < level.NamePriority)
                    {
                        level.NamePriority = priority;
                        level.PairName = reader.GetString();
                    }

                    break;
                case JsonTokenType.Number when level is not null && property is not null && reader.TryGetDouble(out var number):
                    if (!level.Refused)
                    {
                        numbers.Add(new NamedNumber(level.Name, property, number));
                    }

                    // With more than one, "value" comes before "count" and "count" before "amount".
                    var rank = Index(ValueProperties, property);
                    if (rank >= 0 && rank < level.ValuePriority)
                    {
                        level.ValuePriority = rank;
                        level.PairValue = number;
                    }

                    break;
            }

            property = null;
        }

        return numbers;
    }

    private static int Index(string[] names, string name) =>
        Array.FindIndex(names, candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase));

    private sealed class Level(string? name, bool refused)
    {
        public string? Name { get; } = name;

        public bool Refused { get; } = refused;

        public string? PairName { get; set; }

        public int NamePriority { get; set; } = int.MaxValue;

        public double? PairValue { get; set; }

        public int ValuePriority { get; set; } = int.MaxValue;
    }
}
