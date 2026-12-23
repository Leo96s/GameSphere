using System.Buffers;
using System.Text.Json;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>
/// JSON as some games write it: keys without quotes, a last comma, comments, NaN and Infinity, and an object with only
/// one text, which stands for that text. It is rewritten as strict JSON, which then has to be valid as a whole.
/// </summary>
internal sealed class LooseJsonFormat : ISaveFormat
{
    private static readonly SearchValues<byte> WordBytes =
        SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789_$+-."u8);

    public IReadOnlyList<NamedNumber>? Read(ReadOnlyMemory<byte> content, ReadBudget budget)
    {
        // Without anything to rewrite, the strict reader has already refused it.
        if (Rewrite(SaveText.WithoutMark(content).Span, budget, isStart: false) is not { } json)
        {
            return null;
        }

        try
        {
            return JsonNumbers.Parse(json.Span, budget);
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    public bool MayStart(ReadOnlySpan<byte> start) =>
        Rewrite(start, budget: null, isStart: true) is { } json && new JsonFormat().MayStart(json.Span);

    /// <remarks>With <paramref name="isStart"/>, the content is only a start, which can end in the middle of anything.</remarks>
    /// <returns>The strict JSON, or null when there is nothing to rewrite or it cannot be one.</returns>
    private static ReadOnlyMemory<byte>? Rewrite(ReadOnlySpan<byte> content, ReadBudget? budget, bool isStart)
    {
        var position = Skip(content, 0);
        if (position >= content.Length || content[position] is not ((byte)'{' or (byte)'['))
        {
            return null;
        }

        // From the beginning, since comments before the first mark are rewritten too.
        position = 0;
        ArrayBufferWriter<byte>? output = null;
        var copied = 0;
        // The last byte of JSON so far: a punctuation, a quote for a text or "a" for a word.
        var previous = (byte)0;
        var tokens = 0;
        while (position < content.Length)
        {
            if ((++tokens & 1023) == 0)
            {
                budget?.CheckTime();
            }

            var current = content[position];
            var next = position + 1;
            var isKey = previous is (byte)'{' or (byte)',';
            switch (current)
            {
                case (byte)'"':
                    next = EndOfText(content, position);
                    previous = current;
                    break;
                case (byte)'/' when next < content.Length && content[next] is (byte)'/' or (byte)'*':
                    next = EndOfComment(content, position);
                    if (next < 0)
                    {
                        if (!isStart)
                        {
                            return null;
                        }

                        next = content.Length;
                    }

                    // A space, so that what was on each side stays apart.
                    Replace(content, position, next, " "u8);
                    break;
                case (byte)'{' when OnlyText(content, position, out var text, out var close):
                    Replace(content, position, close, content[text]);
                    next = close;
                    previous = (byte)'"';
                    break;
                case (byte)',' when previous is not ((byte)'{' or (byte)'[' or (byte)',' or (byte)':')
                    && Skip(content, next) is var after && after < content.Length && content[after] is (byte)'}' or (byte)']':
                    Replace(content, position, next, default);
                    break;
                case (byte)'{' or (byte)'}' or (byte)'[' or (byte)']' or (byte)':' or (byte)',':
                    previous = current;
                    break;
                case (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n':
                    break;
                default:
                    var length = content[position..].IndexOfAnyExcept(WordBytes);
                    next = length < 0 ? content.Length : position + Math.Max(1, length);
                    var word = content[position..next];
                    var following = Skip(content, next);
                    if (isKey && following < content.Length && content[following] == (byte)':' && IsKey(word))
                    {
                        Replace(content, position, position, "\""u8);
                        Replace(content, next, next, "\""u8);
                    }
                    else if (word.SequenceEqual("NaN"u8) || word.SequenceEqual("Infinity"u8) || word.SequenceEqual("-Infinity"u8))
                    {
                        Replace(content, position, next, "null"u8);
                    }
                    else if (isStart && next == content.Length)
                    {
                        // A word that the end of the start can have cut.
                        Replace(content, position, next, default);
                    }

                    previous = (byte)'a';
                    break;
            }

            position = next;
        }

        if (output is null)
        {
            return null;
        }

        output.Write(content[copied..]);
        return output.WrittenMemory;

        void Replace(ReadOnlySpan<byte> source, int from, int to, ReadOnlySpan<byte> with)
        {
            output ??= new ArrayBufferWriter<byte>(source.Length + 16);
            output.Write(source[copied..from]);
            output.Write(with);
            // What the rewriting adds counts for the size limit, as what a layer gives.
            budget?.Produced(Math.Max(0, with.Length - (to - from)));
            copied = to;
        }
    }

    /// <summary>An identifier or a whole number.</summary>
    private static bool IsKey(ReadOnlySpan<byte> word)
    {
        var digits = word[0] == (byte)'-' ? word[1..] : word;
        if (!digits.IsEmpty && !digits.ContainsAnyExceptInRange((byte)'0', (byte)'9'))
        {
            return true;
        }

        return (char.IsAsciiLetter((char)word[0]) || word[0] is (byte)'_' or (byte)'$') && word.IndexOfAny("+-."u8) < 0;
    }

    /// <summary>Whether an object has only one text, without a key, as in {"123"}.</summary>
    private static bool OnlyText(ReadOnlySpan<byte> content, int open, out Range text, out int end)
    {
        text = default;
        end = 0;
        var start = Skip(content, open + 1);
        if (start >= content.Length || content[start] != (byte)'"')
        {
            return false;
        }

        var after = EndOfText(content, start);
        var close = Skip(content, after);
        if (close >= content.Length || content[close] != (byte)'}')
        {
            return false;
        }

        text = start..after;
        end = close + 1;
        // Not in the place of a key.
        var following = Skip(content, end);
        return following >= content.Length || content[following] != (byte)':';
    }

    /// <returns>The first position at or after this one that is not a space or a whole comment.</returns>
    private static int Skip(ReadOnlySpan<byte> content, int position)
    {
        while (position < content.Length)
        {
            if (content[position] is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n')
            {
                position++;
            }
            else if (content[position] == (byte)'/' && position + 1 < content.Length && content[position + 1] is (byte)'/' or (byte)'*'
                && EndOfComment(content, position) is var end && end >= 0)
            {
                position = end;
            }
            else
            {
                break;
            }
        }

        return position;
    }

    /// <returns>The position after a comment, or -1 when a comment between marks is not closed.</returns>
    private static int EndOfComment(ReadOnlySpan<byte> content, int start)
    {
        var inside = content[(start + 2)..];
        if (content[start + 1] == (byte)'/')
        {
            var line = inside.IndexOfAny((byte)'\r', (byte)'\n');
            return line < 0 ? content.Length : start + 2 + line;
        }

        var close = inside.IndexOf("*/"u8);
        return close < 0 ? -1 : start + 4 + close;
    }

    /// <returns>The position after a text, or the end of the content when it is not closed.</returns>
    private static int EndOfText(ReadOnlySpan<byte> content, int quote)
    {
        for (var position = quote + 1; position < content.Length; position++)
        {
            var found = content[position..].IndexOfAny((byte)'"', (byte)'\\');
            if (found < 0)
            {
                break;
            }

            position += found;
            if (content[position] == (byte)'"')
            {
                return position + 1;
            }
        }

        return content.Length;
    }
}
