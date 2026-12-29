using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;
using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Saves;

/// <summary>
/// Reads the few values that are wanted from a gzipped NBT file of Minecraft, such as <c>level.dat</c>, with limits on
/// size and depth. Each tag takes at least one byte, so the size also limits their number and the time.
/// </summary>
internal static class Nbt
{
    private const int MaxCompressed = 8 * 1024 * 1024;
    private const int MaxBytes = 32 * 1024 * 1024;
    private const int MaxDepth = 64;
    private const byte End = 0, Byte = 1, Short = 2, Int = 3, Long = 4, Float = 5, Double = 6, ByteArray = 7, String = 8, List = 9,
        Compound = 10, IntArray = 11, LongArray = 12;

    /// <summary>The texts and numbers at the paths that are wanted, such as <c>Data/LevelName</c>.</summary>
    /// <exception cref="InvalidDataException">It is not NBT, or goes past a limit.</exception>
    public static IReadOnlyDictionary<string, object> Read(string path, params string[] wanted)
    {
        var content = new MemoryStream();
        using (var file = StoreFile.Open(path, MaxCompressed))
        using (var gzip = new GZipStream(file, CompressionMode.Decompress))
        {
            var buffer = new byte[81920];
            for (var read = gzip.Read(buffer); read > 0; read = gzip.Read(buffer))
            {
                if (content.Length + read > MaxBytes)
                {
                    throw new InvalidDataException("NBT too large.");
                }

                content.Write(buffer, 0, read);
            }
        }

        var reader = new Reader(content.GetBuffer().AsMemory(0, (int)content.Length), [.. wanted]);
        reader.Root();
        return reader.Found;
    }

    private sealed class Reader(ReadOnlyMemory<byte> content, HashSet<string> wanted)
    {
        // The wanted paths and what leads to them. The rest is skipped without making anything of it.
        private readonly HashSet<string> _on =
        [
            .. wanted.SelectMany(path => path.Split('/').Select((_, i) => string.Join('/', path.Split('/').Take(i + 1)))),
        ];
        private int _at;

        public Dictionary<string, object> Found { get; } = [];

        public void Root()
        {
            if (Take(1)[0] != Compound)
            {
                throw new InvalidDataException("NBT without a compound.");
            }

            Text();
            Value(Compound, "", 0);
        }

        private void Value(byte type, string? path, int depth)
        {
            if (depth > MaxDepth)
            {
                throw new InvalidDataException("NBT too deep.");
            }

            var isWanted = path is not null && wanted.Contains(path);
            switch (type)
            {
                case Byte:
                    Take(1);
                    break;
                case Short:
                    Take(2);
                    break;
                case Int or Float:
                    Take(4);
                    break;
                case Long:
                    var number = BinaryPrimitives.ReadInt64BigEndian(Take(8));
                    if (isWanted)
                    {
                        Found[path!] = number;
                    }

                    break;
                case Double:
                    Take(8);
                    break;
                case String:
                    if (isWanted)
                    {
                        Found[path!] = Text();
                    }
                    else
                    {
                        SkipText();
                    }

                    break;
                case ByteArray:
                    Skip(Length(), 1);
                    break;
                case IntArray:
                    Skip(Length(), 4);
                    break;
                case LongArray:
                    Skip(Length(), 8);
                    break;
                case List:
                    var item = Take(1)[0];
                    var count = Length();
                    // A list of nothing has no bytes, however long it says to be.
                    for (var i = 0; item != End && i < count; i++)
                    {
                        Value(item, null, depth + 1);
                    }

                    break;
                case Compound:
                    for (var next = Take(1)[0]; next != End; next = Take(1)[0])
                    {
                        if (path is null)
                        {
                            SkipText();
                            Value(next, null, depth + 1);
                            continue;
                        }

                        var name = Text();
                        var child = path.Length == 0 ? name : path + "/" + name;
                        Value(next, _on.Contains(child) ? child : null, depth + 1);
                    }

                    break;
                default:
                    throw new InvalidDataException("Unknown NBT tag.");
            }
        }

        private ReadOnlySpan<byte> Take(long count)
        {
            if (count < 0 || count > content.Length - _at)
            {
                throw new InvalidDataException("NBT ends too soon.");
            }

            var found = content.Span.Slice(_at, (int)count);
            _at += (int)count;
            return found;
        }

        private int Length() => BinaryPrimitives.ReadInt32BigEndian(Take(4));

        private void Skip(int count, int size) => Take((long)count * size);

        private void SkipText() => Take(BinaryPrimitives.ReadUInt16BigEndian(Take(2)));

        // Java writes its own UTF-8, where each half of a character outside the first plane is written apart.
        private string Text()
        {
            var bytes = Take(BinaryPrimitives.ReadUInt16BigEndian(Take(2)));
            var text = new StringBuilder(bytes.Length);
            for (var i = 0; i < bytes.Length;)
            {
                var (length, value) = bytes[i] switch
                {
                    < 0x80 => (1, bytes[i]),
                    >= 0xC0 and < 0xE0 => (2, bytes[i] & 0x1F),
                    >= 0xE0 and < 0xF0 => (3, bytes[i] & 0x0F),
                    _ => (1, 0xFFFD),
                };
                if (i + length > bytes.Length)
                {
                    break;
                }

                for (var next = 1; next < length; next++)
                {
                    value = (value << 6) | (bytes[i + next] & 0x3F);
                }

                text.Append((char)value);
                i += length;
            }

            return text.ToString();
        }
    }
}
