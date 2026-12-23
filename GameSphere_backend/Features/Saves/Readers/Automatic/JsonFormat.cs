using System.Text.Json;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>Strict JSON.</summary>
internal sealed class JsonFormat : ISaveFormat
{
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
            return JsonNumbers.Parse(content.Span, budget);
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
}
