using System.Buffers;
using System.Buffers.Text;
using System.IO.Compression;
using System.Text;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>Removes one layer around the text of a save: gzip, zlib, Base64 or UTF-16.</summary>
internal static class SaveUnwrapper
{
    private const int MinBase64 = 8;
    private const int Utf16Sample = 4096;
    private static readonly SearchValues<byte> Base64Text = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789+/= \t\r\n"u8);

    /// <returns>What is inside each layer that the content seems to have.</returns>
    public static IEnumerable<ReadOnlyMemory<byte>> Layers(ReadOnlyMemory<byte> content, ReadBudget budget)
    {
        if (IsGzip(content.Span) && Decompress(content, stream => new GZipStream(stream, CompressionMode.Decompress), budget) is { } gzip)
        {
            yield return gzip;
        }

        if (IsZlib(content.Span) && Decompress(content, stream => new ZLibStream(stream, CompressionMode.Decompress), budget) is { } zlib)
        {
            yield return zlib;
        }

        if (FromBase64(SaveText.WithoutMark(content).Span, budget) is { } base64)
        {
            yield return base64;
        }

        if (FromUtf16(content.Span, budget) is { } utf16)
        {
            yield return utf16;
        }
    }

    private static bool IsGzip(ReadOnlySpan<byte> content) => content.StartsWith((ReadOnlySpan<byte>)[0x1F, 0x8B]);

    // Deflate with a valid check of the header and without a preset dictionary.
    private static bool IsZlib(ReadOnlySpan<byte> content) =>
        content.Length > 2 && (content[0] & 0x0F) == 8 && content[0] >> 4 <= 7 && ((content[0] << 8) | content[1]) % 31 == 0 && (content[1] & 0x20) == 0;

    private static ReadOnlyMemory<byte>? Decompress(ReadOnlyMemory<byte> content, Func<Stream, Stream> wrap, ReadBudget budget)
    {
        try
        {
            using var compressed = wrap(new MemoryStream(content.ToArray(), writable: false));
            var output = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = compressed.Read(chunk)) > 0)
            {
                budget.Produced(read);
                budget.CheckTime();
                output.Write(chunk, 0, read);
            }

            return output.GetBuffer().AsMemory(0, (int)output.Length);
        }
        catch (InvalidDataException)
        {
            return null;
        }
    }

    /// <summary>Only when the whole file is Base64.</summary>
    private static ReadOnlyMemory<byte>? FromBase64(ReadOnlySpan<byte> content, ReadBudget budget)
    {
        if (content.Length < MinBase64 || content.ContainsAnyExcept(Base64Text))
        {
            return null;
        }

        var output = new byte[Base64.GetMaxDecodedFromUtf8Length(content.Length)];
        if (Base64.DecodeFromUtf8(content, output, out _, out var written) != OperationStatus.Done || written == 0)
        {
            return null;
        }

        budget.Produced(written);
        return output.AsMemory(0, written);
    }

    private static ReadOnlyMemory<byte>? FromUtf16(ReadOnlySpan<byte> content, ReadBudget budget)
    {
        bool bigEndian;
        if (content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xFE]) || content.StartsWith((ReadOnlySpan<byte>)[0xFE, 0xFF]))
        {
            bigEndian = content[0] == 0xFE;
            content = content[2..];
        }
        else if (content.Length >= 4 && content.Length % 2 == 0)
        {
            // Without a mark: the text of a save is mostly ASCII, so one byte of each pair is zero.
            var sample = content[..Math.Min(content.Length, Utf16Sample)];
            var zeros = new int[2];
            for (var index = 0; index < sample.Length; index++)
            {
                if (sample[index] == 0)
                {
                    zeros[index % 2]++;
                }
            }

            var most = sample.Length / 2 * 6 / 10;
            if (zeros[0] > most == zeros[1] > most)
            {
                return null;
            }

            bigEndian = zeros[0] > most;
        }
        else
        {
            return null;
        }

        try
        {
            var encoding = new UnicodeEncoding(bigEndian, byteOrderMark: false, throwOnInvalidBytes: true);
            if (content.Length % 2 != 0)
            {
                return null;
            }

            var text = Encoding.UTF8.GetBytes(encoding.GetString(content));
            budget.Produced(text.Length);
            return text;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }
}
