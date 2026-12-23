using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Unicode;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>
/// Reads the little-endian values of one block of an Unreal save. Every size is checked against what is left of the
/// block before it is used, and nothing is reserved because of an amount written in the file.
/// </summary>
internal ref struct GvasData(ReadOnlySpan<byte> content)
{
    private ReadOnlySpan<byte> _rest = content;

    public readonly int Length => _rest.Length;

    public readonly bool AtEnd => _rest.IsEmpty;

    public bool TryBytes(long count, out ReadOnlySpan<byte> bytes)
    {
        if (count < 0 || count > _rest.Length)
        {
            bytes = default;
            return false;
        }

        bytes = _rest[..(int)count];
        _rest = _rest[(int)count..];
        return true;
    }

    public bool TrySkip(long count) => TryBytes(count, out _);

    public bool TryByte(out byte value)
    {
        var read = TryBytes(1, out var bytes);
        value = read ? bytes[0] : (byte)0;
        return read;
    }

    public bool TryInt32(out int value)
    {
        var read = TryBytes(4, out var bytes);
        value = read ? BinaryPrimitives.ReadInt32LittleEndian(bytes) : 0;
        return read;
    }

    /// <summary>
    /// A text is its length with the final zero and then its characters. A negative length is of UTF-16, and zero is
    /// an empty text.
    /// </summary>
    /// <param name="budget">A text of UTF-16 is only converted when what it gives still fits.</param>
    /// <param name="text">The characters as UTF-8, without the final zero.</param>
    public bool TryUtf8(ReadBudget budget, out ReadOnlySpan<byte> text)
    {
        text = default;
        if (!TryRaw(out var bytes, out var isWide))
        {
            return false;
        }

        if (!isWide)
        {
            text = bytes;
            return true;
        }

        var characters = MemoryMarshal.Cast<byte, char>(bytes);
        var length = Encoding.UTF8.GetByteCount(characters);
        budget.CheckRoom(length);
        var converted = new byte[length];
        Encoding.UTF8.GetBytes(characters, converted);
        text = converted;
        return true;
    }

    public bool TryText(ReadBudget budget, out string text)
    {
        var read = TryUtf8(budget, out var bytes);
        text = Encoding.UTF8.GetString(bytes);
        return read;
    }

    /// <summary>For a text that is not used: it is only checked, without a copy of it.</summary>
    public bool TrySkipText() => TryRaw(out _, out _);

    /// <summary>As <see cref="TrySkipText()"/>, and says whether the text is "None".</summary>
    public bool TrySkipText(out bool isNone)
    {
        var read = TryRaw(out var bytes, out var isWide);
        isNone = read && (isWide ? MemoryMarshal.Cast<byte, char>(bytes).SequenceEqual("None") : bytes.SequenceEqual("None"u8));
        return read;
    }

    /// <summary>The valid characters of a text, as they are in the file and without the final zero.</summary>
    private bool TryRaw(out ReadOnlySpan<byte> text, out bool isWide)
    {
        text = default;
        isWide = false;
        if (!TryInt32(out var length))
        {
            return false;
        }

        if (length == 0)
        {
            return true;
        }

        if (length > 0)
        {
            if (!TryBytes(length, out var bytes) || bytes[^1] != 0 || !Utf8.IsValid(bytes[..^1]))
            {
                return false;
            }

            text = bytes[..^1];
            return true;
        }

        if (!TryBytes(-2L * length, out var wide) || wide[^1] != 0 || wide[^2] != 0 || !IsValidUtf16(wide[..^2]))
        {
            return false;
        }

        text = wide[..^2];
        isWide = true;
        return true;
    }

    // The bytes are little-endian, as on every machine that runs the server.
    private static bool IsValidUtf16(ReadOnlySpan<byte> bytes)
    {
        var characters = MemoryMarshal.Cast<byte, char>(bytes);
        int found;
        // Every surrogate has to be a high one followed by a low one.
        while ((found = characters.IndexOfAnyInRange('\uD800', '\uDFFF')) >= 0)
        {
            if (found + 1 >= characters.Length || !char.IsSurrogatePair(characters[found], characters[found + 1]))
            {
                return false;
            }

            characters = characters[(found + 2)..];
        }

        return true;
    }
}
