using System.Xml;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>Elements, attributes, pairs such as name and value, and the keys of a property list. A DTD is refused.</summary>
internal sealed class XmlFormat : ISaveFormat
{
    private static readonly string[] NameAttributes = ["name", "key", "id", "stat"];
    private static readonly string[] ValueNames = ["value", "count", "amount"];

    public IReadOnlyList<NamedNumber>? Read(ReadOnlyMemory<byte> content, ReadBudget budget)
    {
        content = SaveText.WithoutMark(content);
        var start = content.Span.IndexOfAnyExcept(" \t\r\n"u8);
        if (start < 0 || content.Span[start] != (byte)'<' || SaveText.Decode(content.Span) is not { } text)
        {
            return null;
        }

        try
        {
            // From the decoded text, so that the declared encoding does not matter after a layer changed it.
            using var reader = XmlReader.Create(new LimitedText(text, budget), new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit,
                XmlResolver = null,
                IgnoreComments = true,
                IgnoreProcessingInstructions = true,
                IgnoreWhitespace = true,
            });
            return Parse(reader, budget);
        }
        catch (XmlException)
        {
            return null;
        }
    }

    public bool MayStart(ReadOnlySpan<byte> start)
    {
        var first = start.IndexOfAnyExcept(" \t\r\n"u8);
        return first >= 0 && start[first] == (byte)'<';
    }

    private static List<NamedNumber>? Parse(XmlReader reader, ReadBudget budget)
    {
        var numbers = new List<NamedNumber>();
        var elements = new Stack<Element>();
        var values = 0;
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    if (elements.Count >= ReadBudget.MaxDepth)
                    {
                        return null;
                    }

                    budget.Values(++values);
                    var isEmpty = reader.IsEmptyElement;
                    var element = Open(reader, elements.Count > 0 ? elements.Peek() : null, numbers, budget, ref values);
                    elements.Push(element);
                    if (isEmpty)
                    {
                        Close(elements, numbers);
                    }

                    break;
                case XmlNodeType.Text or XmlNodeType.CDATA:
                    // Only the first piece: a number is never split.
                    elements.Peek().Text = elements.Peek().Text is null ? reader.Value : string.Empty;
                    break;
                case XmlNodeType.EndElement:
                    Close(elements, numbers);
                    break;
            }
        }

        return numbers;
    }

    private static Element Open(XmlReader reader, Element? parent, List<NamedNumber> numbers, ReadBudget budget, ref int values)
    {
        var tag = reader.LocalName;
        var key = parent?.PendingKey;
        if (parent is not null)
        {
            parent.PendingKey = null;
            parent.HasChildren = true;
        }

        var attributes = new List<(string Name, string Value)>();
        while (reader.MoveToNextAttribute())
        {
            budget.Values(++values);
            attributes.Add((reader.LocalName, reader.Value));
        }

        var pairName = attributes.Where(attribute => NameIndex(attribute.Name) >= 0)
            .OrderBy(attribute => NameIndex(attribute.Name)).Select(attribute => attribute.Value).FirstOrDefault();
        // The containers of a property list have no name of their own.
        var name = key ?? pairName ?? (tag is "dict" or "array" ? parent?.Name : tag);
        var above = parent?.Refused == true;
        var tagRefused = above || CounterVocabulary.Refuses(tag);
        // A name inherited from the level above was already checked there, however long it is.
        var refused = tagRefused || (name is not null && !ReferenceEquals(name, parent?.Name) && CounterVocabulary.Refuses(name));
        // The tag has to group data. Only in the tags of structure does the key or the name decide, and without one
        // they are transparent. The root does not count, unless it is a list.
        var givenName = key ?? pairName;
        var atTop = parent is null ? tag != "array" : parent.AtTop && (tag is "dict" or "object"
            ? givenName is null || RecordVocabulary.IsContainer(givenName)
            : RecordVocabulary.IsContainer(tag));
        var element = new Element(name, tag, key is not null || pairName is not null, attributes.Count)
        {
            AtTop = atTop,
            Refused = refused,
            RefusesMarks = parent?.RefusesMarks == true || (!reader.IsEmptyElement && !tag.Contains('.') && StoryVocabulary.RefusesLevel(name ?? tag)),
            TagRefused = tagRefused,
            PairName = pairName,
        };
        foreach (var (attribute, value) in attributes)
        {
            if (!tagRefused && parent?.RefusesMarks != true && !StoryVocabulary.RefusesLevel(tag) && value is "true" or "True")
            {
                // In a pair, the name of the thing is that of the pair.
                numbers.Add(new NamedNumber(name, pairName is not null && attribute == "value" ? pairName : attribute, 0, atTop, IsTrue: true));
            }

            if (SaveText.TryNumber(value, out var number))
            {
                if (!refused)
                {
                    numbers.Add(new NamedNumber(name, attribute, number, atTop));
                }

                if (pairName is not null)
                {
                    element.OfferValue(attribute, number);
                }
            }
        }

        return element;
    }

    private static void Close(Stack<Element> elements, List<NamedNumber> numbers)
    {
        var element = elements.Pop();
        var parent = elements.Count > 0 ? elements.Peek() : null;
        if (!element.TagRefused && element.PairName is not null && element.PairValue is { } pair)
        {
            numbers.Add(new NamedNumber(parent?.Name, element.PairName, pair, parent?.AtTop ?? true));
        }

        if (element.HasChildren || element.Text is not { } text)
        {
            return;
        }

        var isNumber = SaveText.TryNumber(text, out var number);
        // The tag of an element that was renamed also stands above its number.
        var refused = element.IsRenamed ? element.TagRefused : parent?.Refused == true;
        if (isNumber && !refused && element.Name is not null)
        {
            numbers.Add(new NamedNumber(parent?.Name, element.Name, number, parent?.AtTop ?? true));
        }

        if (!refused && element.Name is { } named)
        {
            var atTop = parent?.AtTop ?? true;
            if (text is "true" or "True" && parent?.RefusesMarks != true)
            {
                numbers.Add(new NamedNumber(parent?.Name, named, 0, atTop, IsTrue: true));
            }
            else if (atTop && StoryVocabulary.IsFurthestChapter(named))
            {
                numbers.Add(new NamedNumber(parent?.Name, named, 0, AtTop: true, Text: text));
            }
        }

        if (parent is null || element.AttributeCount > 0 || element.IsRenamed)
        {
            return;
        }

        // A <key> names the element after it, and <name> and <value> children make a pair.
        if (element.Tag == "key")
        {
            parent.PendingKey = text;
        }

        if (NameIndex(element.Tag) >= 0)
        {
            parent.PairName ??= text;
        }
        else if (isNumber)
        {
            parent.OfferValue(element.Tag, number);
        }
    }

    private static int NameIndex(string name) =>
        Array.FindIndex(NameAttributes, candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase));

    private sealed class Element(string? name, string tag, bool isRenamed, int attributeCount)
    {
        public string? Name { get; } = name;

        public string Tag { get; } = tag;

        public bool IsRenamed { get; } = isRenamed;

        public int AttributeCount { get; } = attributeCount;

        public bool HasChildren { get; set; }

        public string? Text { get; set; }

        public string? PendingKey { get; set; }

        public string? PairName { get; set; }

        public double? PairValue { get; private set; }

        public bool AtTop { get; init; }

        public bool Refused { get; init; }

        public bool RefusesMarks { get; init; }

        public bool TagRefused { get; init; }

        private int _valuePriority = int.MaxValue;

        /// <summary>With more than one, "value" comes before "count" and "count" before "amount".</summary>
        public void OfferValue(string name, double value)
        {
            var priority = Array.FindIndex(ValueNames, candidate => candidate.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (priority >= 0 && priority < _valuePriority)
            {
                _valuePriority = priority;
                PairValue = value;
            }
        }
    }

    /// <summary>
    /// The XML reader takes a whole element at once, so the time and the number of attributes are checked here, as
    /// the text is handed to it.
    /// </summary>
    private sealed class LimitedText(string text, ReadBudget budget) : TextReader
    {
        private const int MaxAttributes = 10_000;

        private int _position;
        private Part _part;
        private char _quote;
        private int _attributes;
        private int _run;

        private enum Part
        {
            Content,
            Opening,
            Declaration,
            Tag,
            Quoted,
            Comment,
            CData,
            Instruction,
        }

        public override int Read(char[] buffer, int index, int count)
        {
            budget.CheckTime();
            var length = Math.Min(count, text.Length - _position);
            text.CopyTo(_position, buffer, index, length);
            _position += length;
            foreach (var character in buffer.AsSpan(index, length))
            {
                Follow(character);
            }

            return length;
        }

        private void Follow(char character)
        {
            switch (_part)
            {
                case Part.Content when character == '<':
                    _part = Part.Opening;
                    break;
                case Part.Opening:
                    _attributes = 0;
                    _run = 0;
                    _part = character switch { '!' => Part.Declaration, '?' => Part.Instruction, _ => Part.Tag };
                    break;
                case Part.Declaration:
                    _part = character switch { '-' => Part.Comment, '[' => Part.CData, _ => Part.Tag };
                    break;
                case Part.Tag when character is '"' or '\'':
                    if (++_attributes > MaxAttributes)
                    {
                        throw new ReadLimitException();
                    }

                    _quote = character;
                    _part = Part.Quoted;
                    break;
                case Part.Tag when character == '>':
                    _part = Part.Content;
                    break;
                case Part.Quoted when character == _quote:
                    _part = Part.Tag;
                    break;
                case Part.Comment:
                    EndAfter(character, '-', 2);
                    break;
                case Part.CData:
                    EndAfter(character, ']', 2);
                    break;
                case Part.Instruction:
                    EndAfter(character, '?', 1);
                    break;
            }
        }

        /// <summary>Back to the content at a ">" that comes after enough of the mark.</summary>
        private void EndAfter(char character, char mark, int needed)
        {
            if (character == '>' && _run >= needed)
            {
                _part = Part.Content;
            }

            _run = character == mark ? _run + 1 : 0;
        }
    }
}
