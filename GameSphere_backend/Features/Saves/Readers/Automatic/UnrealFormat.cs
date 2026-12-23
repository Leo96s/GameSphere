using System.Buffers;
using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>
/// The saves of Unreal Engine 4 and 5, until 5.3 (GVAS). Their properties are rewritten as strict JSON, so that names,
/// lists, levels and collections follow the same rules as the other formats. Nothing is turned into types and no class
/// name of the file is used.
/// </summary>
internal sealed class UnrealFormat : ISaveFormat
{
    public IReadOnlyList<NamedNumber>? Read(ReadOnlyMemory<byte> content, ReadBudget budget)
    {
        if (!content.Span.StartsWith("GVAS"u8))
        {
            return null;
        }

        var data = new GvasData(content.Span[4..]);
        if (!Header(ref data))
        {
            return null;
        }

        // What comes after the last "None" of the root is left alone.
        var translation = new Translation(budget);
        return translation.Properties(ref data, isRoot: true) ? JsonNumbers.Parse(translation.Json, budget) : null;
    }

    /// <summary>It is recognised by its signature, and is left out of the search for a XOR.</summary>
    public bool MayStart(ReadOnlySpan<byte> start) => false;

    private static bool Header(ref GvasData data)
    {
        if (!data.TryInt32(out var version) || version is not (2 or 3)
            || !data.TryInt32(out var unreal4) || unreal4 is < 503 or > 522)
        {
            return false;
        }

        // From 1011 the tags of the properties have more data, and from 1012 (Unreal 5.4) they are others.
        if (version == 3 && (!data.TryInt32(out var unreal5) || unreal5 is < 1000 or > 1010))
        {
            return false;
        }

        // The engine version and its branch, the custom versions and the name of the class.
        return data.TrySkip((3 * sizeof(ushort)) + sizeof(uint))
            && data.TrySkipText()
            && data.TryInt32(out var format) && format == 3
            && data.TryInt32(out var versions) && data.TrySkip(20L * versions)
            && data.TrySkipText();
    }

    /// <summary>The tag and the content of one property.</summary>
    private readonly ref struct Tag
    {
        /// <summary>Null for the "None" that ends a list of properties.</summary>
        public string? Name { get; init; }

        public string Type { get; init; }

        public int Index { get; init; }

        public ReadOnlySpan<byte> Content { get; init; }

        /// <summary>The inner type of a list or a set, or the type of the keys of a map.</summary>
        public string First { get; init; }

        /// <summary>The type of the values of a map.</summary>
        public string Second { get; init; }

        public byte Flag { get; init; }

        /// <summary>A byte of an enumeration, whose value is a name.</summary>
        public bool IsEnum { get; init; }
    }

    /// <summary>The JSON of one reading.</summary>
    private sealed class Translation(ReadBudget budget)
    {
        private static readonly SearchValues<byte> Escaped = SearchValues.Create(
            [.. Enumerable.Range(0, 0x20).Select(value => (byte)value), (byte)'"', (byte)'\\']);

        private readonly MemoryStream _json = new();
        private int _depth;
        private int _steps;

        public ReadOnlySpan<byte> Json => _json.GetBuffer().AsSpan(0, (int)_json.Length);

        /// <returns>Whether the block has properties up to a "None". When it has not, what was written is dropped by the caller.</returns>
        public bool Properties(ref GvasData data, bool isRoot)
        {
            var arrays = StaticArrays(data);
            Open((byte)'{');
            while (true)
            {
                Step();
                if (!TryTag(ref data, out var tag))
                {
                    return false;
                }

                if (tag.Name is null)
                {
                    break;
                }

                if (!Property(tag, isRoot, arrays?.Contains(tag.Name) == true))
                {
                    return false;
                }
            }

            Close((byte)'}');
            return true;
        }

        /// <summary>
        /// The names of a block that have an element other than the first: they are static arrays, lists that give no
        /// measure. Only the tags are read here and the contents are skipped, so this stays linear.
        /// </summary>
        private HashSet<string>? StaticArrays(GvasData data)
        {
            HashSet<string>? names = null;
            while (TryTag(ref data, out var tag) && tag.Name is not null)
            {
                Step();
                if (tag.Index != 0)
                {
                    (names ??= []).Add(tag.Name);
                }
            }

            return names;
        }

        /// <summary>The tag and the content of one property, or the "None" that ends a list, which has no name.</summary>
        /// <returns>False when the tag is wrong, so that the list cannot go on.</returns>
        private bool TryTag(ref GvasData data, out Tag tag)
        {
            tag = default;
            if (!data.TryText(budget, out var name) || name.Length == 0)
            {
                return false;
            }

            if (name == "None")
            {
                return true;
            }

            if (!data.TryText(budget, out var type) || type.Length == 0 || !data.TryInt32(out var size) || !data.TryInt32(out var index))
            {
                return false;
            }

            var first = string.Empty;
            var second = string.Empty;
            byte flag = 0;
            var isNone = true;
            var read = type switch
            {
                "StructProperty" => data.TrySkipText() && data.TrySkip(16),
                "BoolProperty" => data.TryByte(out flag),
                "EnumProperty" => data.TrySkipText(),
                "ByteProperty" => data.TrySkipText(out isNone),
                "ArrayProperty" or "SetProperty" => data.TryText(budget, out first),
                "MapProperty" => data.TryText(budget, out first) && data.TryText(budget, out second),
                _ => true,
            };
            if (!read || !data.TryByte(out var hasId) || hasId > 1 || !data.TrySkip(16 * hasId) || !data.TryBytes(size, out var content))
            {
                return false;
            }

            tag = new Tag
            {
                Name = name, Type = type, Index = index, Content = content, First = first, Second = second, Flag = flag, IsEnum = !isNone,
            };
            return true;
        }

        /// <returns>False when the file is refused.</returns>
        private bool Property(Tag tag, bool isRoot, bool isStaticArray)
        {
            var type = tag.Type;
            var content = tag.Content;
            var name = WithoutSuffix(tag.Name!);
            var mark = Mark();
            Key(Encoding.UTF8.GetBytes(name));
            var value = new GvasData(content);
            var scalar = tag.IsEnum ? "EnumProperty" : type;
            var written = type switch
            {
                "BoolProperty" => content.IsEmpty && Boolean(tag.Flag),
                "StructProperty" => Properties(ref value, isRoot: false) && value.AtEnd,
                "ArrayProperty" => tag.First == "StructProperty" ? Structs(ref value) : Simple(ref value, name, tag.First),
                "SetProperty" => value.TryInt32(out var removed) && removed == 0 && Simple(ref value, name, tag.First),
                "MapProperty" => Map(ref value, tag.First, tag.Second),
                _ => Scalar(ref value, scalar) && value.AtEnd,
            };
            if (!written || isStaticArray)
            {
                Rollback(mark);
            }

            // A text of the root that is not valid refuses the file.
            var text = new GvasData(content);
            return written || !isRoot || !IsText(scalar) || text.TrySkipText();
        }

        /// <summary>A list of structs has one more tag, before its elements.</summary>
        private bool Structs(ref GvasData data)
        {
            if (!data.TryInt32(out var count) || count < 0 || count > data.Length
                || !data.TrySkipText() || !data.TryText(budget, out var type) || type != "StructProperty"
                || !data.TryInt32(out var size) || !data.TryInt32(out _) || !data.TrySkipText() || !data.TrySkip(16)
                || !data.TryByte(out var hasId) || hasId > 1 || !data.TrySkip(16 * hasId) || size != data.Length)
            {
                return false;
            }

            Open((byte)'[');
            for (var index = 0; index < count; index++)
            {
                Separate();
                if (!Properties(ref data, isRoot: false))
                {
                    return false;
                }
            }

            Close((byte)']');
            return data.AtEnd;
        }

        /// <summary>
        /// A list of simple values, only for the collections of the dictionary: an image kept in bytes would otherwise
        /// use up the limits.
        /// </summary>
        private bool Simple(ref GvasData data, string name, string type)
        {
            if (CounterVocabulary.Collection(name) is null || !data.TryInt32(out var count) || count < 0 || count > data.Length
                || !(IsNumber(type) || IsText(type) || type == "BoolProperty"))
            {
                return false;
            }

            // Bytes of an enumeration are written as their names, so they take more than one byte each. Numeric bytes,
            // as in an image or a mask, are no entries of a collection.
            if (type == "ByteProperty" && count > 0)
            {
                if (data.Length == count)
                {
                    return false;
                }

                type = "EnumProperty";
            }

            Open((byte)'[');
            for (var index = 0; index < count; index++)
            {
                Step();
                // Unreal saves an empty name as "None", so it is an empty position of the list.
                var ahead = data;
                if (type == "NameProperty" && ahead.TrySkipText(out var isNone) && isNone)
                {
                    data = ahead;
                    continue;
                }

                Separate();
                if (!Scalar(ref data, type))
                {
                    return false;
                }
            }

            Close((byte)']');
            return data.AtEnd;
        }

        private bool Map(ref GvasData data, string keyType, string valueType)
        {
            if (!(IsNumber(keyType) || IsText(keyType)) || !(IsNumber(valueType) || IsText(valueType) || valueType is "BoolProperty" or "StructProperty")
                || !data.TryInt32(out var removed) || removed != 0 || !data.TryInt32(out var count) || count < 0 || count > data.Length)
            {
                return false;
            }

            Open((byte)'{');
            for (var index = 0; index < count; index++)
            {
                Step();
                if (IsText(keyType))
                {
                    if (!data.TryUtf8(budget, out var key))
                    {
                        return false;
                    }

                    Key(keyType == "EnumProperty" ? AfterColons(key) : key);
                }
                else
                {
                    if (!TryNumber(ref data, keyType, out var key))
                    {
                        return false;
                    }

                    Key(Encoding.UTF8.GetBytes(key));
                }

                if (!(valueType == "StructProperty" ? Properties(ref data, isRoot: false) : Scalar(ref data, valueType)))
                {
                    return false;
                }
            }

            Close((byte)'}');
            return data.AtEnd;
        }

        /// <summary>One value without a tag, as a property, a list and a map hold it.</summary>
        private bool Scalar(ref GvasData data, string type)
        {
            if (type == "BoolProperty")
            {
                return data.TryByte(out var flag) && Boolean(flag);
            }

            if (IsText(type))
            {
                if (!data.TryUtf8(budget, out var text))
                {
                    return false;
                }

                Text(type == "EnumProperty" ? AfterColons(text) : text);
                return true;
            }

            if (!TryNumber(ref data, type, out var number))
            {
                return false;
            }

            // NaN and the infinities are not numbers of JSON.
            Write(number is "NaN" or "Infinity" or "-Infinity" ? "null"u8 : Encoding.UTF8.GetBytes(number));
            return true;
        }

        private bool Boolean(byte flag)
        {
            Write(flag != 0 ? "true"u8 : "false"u8);
            return true;
        }

        private static bool IsText(string type) => type is "StrProperty" or "NameProperty" or "EnumProperty";

        private static bool IsNumber(string type) => Width(type) > 0;

        private static int Width(string type) => type switch
        {
            "ByteProperty" or "Int8Property" => 1,
            "Int16Property" or "UInt16Property" => 2,
            "IntProperty" or "UInt32Property" or "FloatProperty" => 4,
            "Int64Property" or "UInt64Property" or "DoubleProperty" => 8,
            _ => 0,
        };

        private static bool TryNumber(ref GvasData data, string type, out string number)
        {
            number = string.Empty;
            var width = Width(type);
            if (width == 0 || !data.TryBytes(width, out var bytes))
            {
                return false;
            }

            var culture = CultureInfo.InvariantCulture;
            number = type switch
            {
                "ByteProperty" => bytes[0].ToString(culture),
                "Int8Property" => ((sbyte)bytes[0]).ToString(culture),
                "Int16Property" => BinaryPrimitives.ReadInt16LittleEndian(bytes).ToString(culture),
                "UInt16Property" => BinaryPrimitives.ReadUInt16LittleEndian(bytes).ToString(culture),
                "IntProperty" => BinaryPrimitives.ReadInt32LittleEndian(bytes).ToString(culture),
                "UInt32Property" => BinaryPrimitives.ReadUInt32LittleEndian(bytes).ToString(culture),
                "Int64Property" => BinaryPrimitives.ReadInt64LittleEndian(bytes).ToString(culture),
                "UInt64Property" => BinaryPrimitives.ReadUInt64LittleEndian(bytes).ToString(culture),
                "FloatProperty" => BinaryPrimitives.ReadSingleLittleEndian(bytes).ToString(culture),
                _ => BinaryPrimitives.ReadDoubleLittleEndian(bytes).ToString(culture),
            };
            return true;
        }

        /// <summary>Of "EKind::Boss", only "Boss" is kept.</summary>
        private static ReadOnlySpan<byte> AfterColons(ReadOnlySpan<byte> text)
        {
            var colons = text.LastIndexOf("::"u8);
            return colons < 0 ? text : text[(colons + 2)..];
        }

        /// <summary>Blueprints write "Kills_10_" and 32 hexadecimal digits after the name that was given.</summary>
        private static string WithoutSuffix(string name)
        {
            const int Id = 32;
            var underscore = name.Length - Id - 1;
            if (underscore < 0 || name[underscore] != '_' || !name.Skip(underscore + 1).All(char.IsAsciiHexDigit))
            {
                return name;
            }

            var start = underscore;
            while (start > 0 && char.IsAsciiDigit(name[start - 1]))
            {
                start--;
            }

            return start < underscore && start > 1 && name[start - 1] == '_' ? name[..(start - 1)] : name;
        }

        private void Step()
        {
            if ((++_steps & 1023) == 0)
            {
                budget.CheckTime();
            }
        }

        private void Open(byte bracket)
        {
            // The same depth as in JSON, which also keeps the recursion short.
            if (++_depth > ReadBudget.MaxDepth)
            {
                throw new ReadLimitException();
            }

            Write([bracket]);
        }

        private void Close(byte bracket)
        {
            _depth--;
            Write([bracket]);
        }

        /// <summary>A comma, unless this is the first entry of its object or list.</summary>
        private void Separate()
        {
            if (Json[^1] is not ((byte)'{' or (byte)'['))
            {
                Write(","u8);
            }
        }

        private void Key(ReadOnlySpan<byte> key)
        {
            Separate();
            Text(key);
            Write(":"u8);
        }

        private void Text(ReadOnlySpan<byte> text)
        {
            Write("\""u8);
            int found;
            while ((found = text.IndexOfAny(Escaped)) >= 0)
            {
                Write(text[..found]);
                var value = text[found];
                Write(value is (byte)'"' or (byte)'\\' ? [(byte)'\\', value] : Encoding.UTF8.GetBytes($"\\u{value:x4}"));
                text = text[(found + 1)..];
                Step();
            }

            Write(text);
            Write("\""u8);
        }

        private void Write(ReadOnlySpan<byte> bytes)
        {
            // Counted before the buffer grows, so that it never passes the limit.
            budget.Produced(bytes.Length);
            _json.Write(bytes);
        }

        private (long Length, int Depth) Mark() => (_json.Length, _depth);

        private void Rollback((long Length, int Depth) mark)
        {
            _json.SetLength(mark.Length);
            _depth = mark.Depth;
        }
    }
}
