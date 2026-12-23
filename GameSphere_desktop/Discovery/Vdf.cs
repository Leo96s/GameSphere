using System.Text;

namespace GameSphere_desktop.Discovery;

/// <summary>A value of Valve's format: either a text or a list of named values.</summary>
internal sealed class VdfNode
{
    public string? Value { get; init; }

    public List<(string Name, VdfNode Node)> Children { get; } = [];

    public string? Text(string name) => At(name).FirstOrDefault()?.Value;

    /// <summary>
    /// Every value at a path. Names repeat and change case between Steam versions, so there may be more than one.
    /// </summary>
    public IEnumerable<VdfNode> At(params string[] path)
        => path.Aggregate<string, IEnumerable<VdfNode>>([this], (nodes, name) => nodes
            .SelectMany(node => node.Children)
            .Where(child => child.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            .Select(child => child.Node));
}

/// <summary>Reads the text form (.vdf and .acf).</summary>
internal sealed class VdfText
{
    private readonly string _text;
    private int _position;

    private VdfText(string text) => _text = text;

    public static VdfNode Read(string path) => new VdfText(StoreFile.ReadText(path)).ReadMap(0);

    private VdfNode ReadMap(int depth)
    {
        if (depth > StoreFile.MaxDepth)
        {
            throw new InvalidDataException("VDF too deep.");
        }

        var map = new VdfNode();
        while (Next() is { } name)
        {
            if (name is { IsText: false, Text: "}" } && depth > 0)
            {
                return map;
            }

            var value = Next();
            if (!name.IsText || value is null)
            {
                throw new InvalidDataException("VDF without a name or a value.");
            }

            map.Children.Add((name.Text, value switch
            {
                { IsText: true } text => new VdfNode { Value = text.Text },
                { Text: "{" } => ReadMap(depth + 1),
                _ => throw new InvalidDataException("Unexpected VDF bracket."),
            }));
        }

        return depth == 0 ? map : throw new InvalidDataException("VDF cut short.");
    }

    private Token? Next()
    {
        SkipBlanks();
        if (_position == _text.Length)
        {
            return null;
        }

        var first = _text[_position];
        if (first is '{' or '}')
        {
            _position++;
            return new Token(first.ToString(), IsText: false);
        }

        return new Token(first == '"' ? ReadQuoted() : ReadPlain(), IsText: true);
    }

    private void SkipBlanks()
    {
        while (_position < _text.Length)
        {
            if (char.IsWhiteSpace(_text[_position]))
            {
                _position++;
            }
            else if (string.CompareOrdinal(_text, _position, "//", 0, 2) == 0)
            {
                SkipPast('\n');
            }
            else if (_text[_position] == '[')
            {
                // A condition such as [$WIN32] after a value.
                SkipPast(']');
            }
            else
            {
                return;
            }
        }
    }

    private void SkipPast(char end)
    {
        var index = _text.IndexOf(end, _position);
        _position = index < 0 ? _text.Length : index + 1;
    }

    private string ReadQuoted()
    {
        var value = new StringBuilder();
        for (_position++; _position < _text.Length; _position++)
        {
            var current = _text[_position];
            if (current == '"')
            {
                _position++;
                return value.ToString();
            }

            if (current == '\\' && _position + 1 < _text.Length)
            {
                current = _text[++_position] switch
                {
                    'n' => '\n',
                    't' => '\t',
                    var escaped => escaped,
                };
            }

            value.Append(current);
        }

        throw new InvalidDataException("VDF cut short.");
    }

    private string ReadPlain()
    {
        var start = _position;
        while (_position < _text.Length && !char.IsWhiteSpace(_text[_position]) && _text[_position] is not ('{' or '}' or '"'))
        {
            _position++;
        }

        return _text[start.._position];
    }

    private sealed record Token(string Text, bool IsText);
}

/// <summary>Reads the binary form, whose names are either written in place or numbers into a table.</summary>
internal ref struct VdfBinary(ReadOnlySpan<byte> data, IReadOnlyList<string>? names)
{
    private readonly ReadOnlySpan<byte> _data = data;
    private int _position = 0;

    public static VdfNode Read(ReadOnlySpan<byte> data, IReadOnlyList<string>? names = null)
        => new VdfBinary(data, names).ReadMap(0);

    private VdfNode ReadMap(int depth)
    {
        if (depth > StoreFile.MaxDepth)
        {
            throw new InvalidDataException("VDF too deep.");
        }

        var map = new VdfNode();
        for (var type = Take(1)[0]; type != 8; type = Take(1)[0])
        {
            var name = names is null ? ReadText() : ReadName(names);
            map.Children.Add((name, type switch
            {
                0 => ReadMap(depth + 1),
                1 => new VdfNode { Value = ReadText() },
                2 => new VdfNode { Value = BitConverter.ToInt32(Take(4)).ToString() },
                7 => new VdfNode { Value = BitConverter.ToUInt64(Take(8)).ToString() },
                10 => new VdfNode { Value = BitConverter.ToInt64(Take(8)).ToString() },
                3 or 4 or 6 => Skip(4),
                _ => throw new InvalidDataException("Unknown VDF type."),
            }));
        }

        return map;
    }

    private VdfNode Skip(int length)
    {
        Take(length);
        return new VdfNode();
    }

    private string ReadName(IReadOnlyList<string> table)
    {
        var index = BitConverter.ToUInt32(Take(4));
        return index < table.Count ? table[(int)index] : throw new InvalidDataException("Unknown VDF name.");
    }

    private string ReadText()
    {
        var length = _data[_position..].IndexOf((byte)0);
        if (length < 0)
        {
            throw new InvalidDataException("VDF cut short.");
        }

        var text = Encoding.UTF8.GetString(_data.Slice(_position, length));
        _position += length + 1;
        return text;
    }

    private ReadOnlySpan<byte> Take(int length)
    {
        if (length > _data.Length - _position)
        {
            throw new InvalidDataException("VDF cut short.");
        }

        var bytes = _data.Slice(_position, length);
        _position += length;
        return bytes;
    }
}
