using System.Globalization;
using System.Text.Json;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>
/// The numbers and collections of JSON content, for both readers of JSON: objects, lists, pairs such as name and value,
/// texts with only digits and the objects that Easy Save 3 puts around a value.
/// </summary>
internal static class JsonNumbers
{
    private const int MaxDigits = 13;
    private static readonly string[] NameProperties = ["name", "key", "id", "stat"];
    private static readonly string[] ValueProperties = ["value", "count", "amount"];

    /// <exception cref="JsonException">The content is not strict JSON.</exception>
    public static List<NamedNumber> Parse(ReadOnlySpan<byte> content, ReadBudget budget)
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
                if (levels.Peek() is { IsEmpty: true } first)
                {
                    first.IsEasySave = property == "__type";
                    first.IsEmpty = false;
                }

                continue;
            }

            if (reader.TokenType is JsonTokenType.EndObject or JsonTokenType.EndArray)
            {
                Close(levels.Pop(), numbers);
                continue;
            }

            budget.Values(++values);
            var level = levels.Count > 0 ? levels.Peek() : null;
            var key = property;
            property = null;
            var digits = Digits(reader);
            // The "value" of Easy Save takes the name and the position of its object.
            Level? replaced = null;
            if (level is { IsEasySave: true } && key == "value")
            {
                replaced = level;
                // A pair that the object also has, such as a name and a value, stays.
                if (digits is not null || reader.TokenType == JsonTokenType.Number)
                {
                    level.OfferValue(key, digits ?? reader.GetDouble());
                }

                key = level.Property;
                level = level.Above;
            }

            switch (reader.TokenType)
            {
                case JsonTokenType.StartObject:
                case JsonTokenType.StartArray:
                    levels.Push(new Level(key, level, reader.TokenType == JsonTokenType.StartArray, replaced));
                    break;
                case JsonTokenType.String when level is not null:
                    var priority = key is null ? -1 : Index(NameProperties, key);
                    // Only the texts that are needed are decoded: names of pairs and what a collection counts.
                    var isPairName = priority >= 0 && priority < level.NamePriority;
                    var isIdentity = priority >= 0 && level.Above?.IsCollection == true;
                    var text = level.IsCollection ? TextOrNull(ref reader) : isPairName || isIdentity ? reader.GetString() : null;
                    Add(level, replaced, Kind.Text, text);
                    if (key is not null && !level.Refused)
                    {
                        if (!level.RefusesMarks && !reader.ValueIsEscaped && (reader.ValueSpan.SequenceEqual("true"u8) || reader.ValueSpan.SequenceEqual("True"u8)))
                        {
                            numbers.Add(new NamedNumber(level.Name, key, 0, level.AtTop, IsTrue: true));
                        }
                        else if (level.AtTop && StoryVocabulary.IsFurthestChapter(key!) && TextOrNull(ref reader) is { } chapter)
                        {
                            numbers.Add(new NamedNumber(level.Name, key, 0, AtTop: true, Text: chapter));
                        }
                    }

                    if (key is null)
                    {
                        break;
                    }

                    if (text is not null)
                    {
                        level.OfferIdentity(key, text);
                    }

                    if (isPairName)
                    {
                        level.NamePriority = priority;
                        level.PairName = text;
                    }

                    if (digits is { } counted)
                    {
                        Number(numbers, level, key, counted);
                    }

                    break;
                case JsonTokenType.Number when level is not null && reader.TryGetDouble(out var number):
                    Add(level, replaced, Kind.Number, number);
                    if (key is not null)
                    {
                        level.OfferIdentity(key, number);
                        Number(numbers, level, key, number);
                    }

                    break;
                case JsonTokenType.True or JsonTokenType.False:
                    Add(level, replaced, Kind.Boolean, reader.TokenType == JsonTokenType.True);
                    if (key is not null && !level.Refused && !level.RefusesMarks && reader.TokenType == JsonTokenType.True)
                    {
                        numbers.Add(new NamedNumber(level.Name, key, 0, level.AtTop, IsTrue: true));
                    }

                    break;
                case JsonTokenType.Null:
                    Add(level, replaced, Kind.Other, null);
                    break;
            }
        }

        return numbers;
    }

    private static void Number(List<NamedNumber> numbers, Level level, string property, double number)
    {
        if (!level.Refused)
        {
            numbers.Add(new NamedNumber(level.Name, property, number, level.AtTop));
        }

        level.OfferValue(property, number);
    }

    private static void Close(Level closed, List<NamedNumber> numbers)
    {
        if (!closed.Refused && closed.PairName is not null && closed.PairValue is { } pair)
        {
            numbers.Add(new NamedNumber(closed.Name, closed.PairName, pair, closed.AtTop));
        }

        if (closed.Count is { } count)
        {
            numbers.Add(new NamedNumber(closed.Above?.Name, closed.Property!, count, IsList: true));
        }

        // An object with its own "id" or "name" is told apart by it, and otherwise by what Easy Save has inside.
        var (kind, value) = closed.Identity is { } identity ? (Kind.Object, identity)
            : closed.Unwrapped ?? (closed.IsList ? Kind.Other : Kind.Object, null);
        Add(closed.Above, closed.Replaced, kind, value);
    }

    /// <summary>Gives an entry to the level above, or to the object of Easy Save whose "value" this is.</summary>
    private static void Add(Level? above, Level? replaced, Kind kind, object? value)
    {
        if (replaced is null)
        {
            above?.Add(kind, value);
        }
        else
        {
            replaced.Unwrapped = (kind, value);
        }
    }

    /// <returns>The number of a text that has only digits, or null.</returns>
    private static long? Digits(in Utf8JsonReader reader) =>
        reader.TokenType == JsonTokenType.String && !reader.ValueIsEscaped && reader.ValueSpan.Length is > 0 and <= MaxDigits
            && !reader.ValueSpan.ContainsAnyExceptInRange((byte)'0', (byte)'9')
                ? long.Parse(reader.ValueSpan, CultureInfo.InvariantCulture)
                : null;

    /// <returns>The text, or null when it is not valid, which only refuses the collection that has it.</returns>
    private static string? TextOrNull(ref Utf8JsonReader reader)
    {
        try
        {
            return reader.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private static int Index(string[] names, string name) =>
        Array.FindIndex(names, candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase));

    private enum Kind
    {
        Text,
        Number,
        Boolean,
        Object,
        Other,
    }

    /// <summary>One object or list that is open.</summary>
    private sealed class Level
    {
        private readonly Entries? _entries;
        private object? _id;
        private object? _name;
        private int _valuePriority = int.MaxValue;

        /// <param name="replaced">The object of Easy Save whose "value" this is, in the same position.</param>
        public Level(string? property, Level? above, bool isList, Level? replaced)
        {
            Property = property;
            Above = above;
            IsList = isList;
            // The items of a list have the name of the list.
            Name = property ?? above?.Name;
            Replaced = replaced;
            // What depends on the name is worked out once: items of a list and values of Easy Save take the result,
            // so that a very long name is not looked at again for each of them.
            bool isCollection;
            if (replaced is not null)
            {
                Refused = replaced.Refused;
                RefusesMarks = replaced.RefusesMarks;
                AtTop = !isList && replaced.AtTop;
                isCollection = replaced.IsCollection;
            }
            else
            {
                Refused = above?.Refused == true || (property is not null && CounterVocabulary.Refuses(property));
                RefusesMarks = above?.RefusesMarks == true || (property is not null && StoryVocabulary.RefusesLevel(property));
                AtTop = !isList && (above is null || (above.AtTop && property is not null && RecordVocabulary.IsContainer(property)));
                isCollection = !Refused && property is not null && CounterVocabulary.Collection(property) is not null;
            }

            if (isCollection)
            {
                _entries = new Entries();
            }
        }

        public Level? Replaced { get; }

        /// <summary>The entry that the "value" of Easy Save gives, when this object has one.</summary>
        public (Kind Kind, object? Value)? Unwrapped { get; set; }

        public string? Property { get; }

        public Level? Above { get; }

        public string? Name { get; }

        public bool IsList { get; }

        public bool IsCollection => _entries is not null;

        public bool Refused { get; }

        public bool RefusesMarks { get; }

        /// <summary>Whether this and every level above only group data, so that a level here is that of the player.</summary>
        public bool AtTop { get; }

        public bool IsEmpty { get; set; } = true;

        public bool IsEasySave { get; set; }

        public string? PairName { get; set; }

        public int NamePriority { get; set; } = int.MaxValue;

        public double? PairValue { get; private set; }

        /// <summary>What tells an object of a list from the others: its "id", or else its "name".</summary>
        public object? Identity => _id is not null ? ("id", _id) : _name is not null ? ("name", _name) : null;

        /// <summary>How many entries a collection has, or null when this is not one that can be counted.</summary>
        public int? Count => _entries?.Count(IsList);

        /// <summary>With more than one, "value" comes before "count" and "count" before "amount".</summary>
        public void OfferValue(string property, double value)
        {
            var priority = Index(ValueProperties, property);
            if (priority >= 0 && priority < _valuePriority)
            {
                _valuePriority = priority;
                PairValue = value;
            }
        }

        public void OfferIdentity(string property, object value)
        {
            if (property.Equals("id", StringComparison.OrdinalIgnoreCase))
            {
                _id = value;
            }
            else if (property.Equals("name", StringComparison.OrdinalIgnoreCase))
            {
                _name = value;
            }
        }

        public void Add(Kind kind, object? value) => _entries?.Add(kind, value);
    }

    /// <summary>The direct entries of a collection. Their texts never leave this class.</summary>
    private sealed class Entries
    {
        private readonly HashSet<object> _different = [];
        private Kind? _kind;
        private int _true;
        private bool _mixed;

        public void Add(Kind kind, object? value)
        {
            _mixed |= kind == Kind.Other || value is null || (_kind ??= kind) != kind;
            if (value is true)
            {
                _true++;
            }
            else if (value is not (null or false))
            {
                _different.Add(value);
            }
        }

        /// <summary>A list can be empty; an object is only a collection when it has booleans and nothing else.</summary>
        public int? Count(bool isList) =>
            _mixed || (!isList && _kind != Kind.Boolean) ? null : _kind == Kind.Boolean ? _true : _different.Count;
    }
}
