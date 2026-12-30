using System.Globalization;
using System.Text;

namespace GameSphere_backend.Features.Saves.Readers.Automatic;

/// <summary>
/// A number of a save, with its name and the name of the level above it. <c>AtTop</c> says that every level above only
/// groups data and none is a list, and <c>IsList</c> that the value is how many entries a collection with this name has.
/// </summary>
internal readonly record struct NamedNumber(string? Parent, string Name, double Value, bool AtTop = false, bool IsList = false, bool IsTrue = false, string? Text = null);

/// <summary>Interprets one text format. Nothing of the content is executed or turned into types.</summary>
internal interface ISaveFormat
{
    /// <returns>The numbers of the content, or null when the whole content is not of this format.</returns>
    IReadOnlyList<NamedNumber>? Read(ReadOnlyMemory<byte> content, ReadBudget budget);

    /// <returns>Whether content that begins like this can be of this format.</returns>
    bool MayStart(ReadOnlySpan<byte> start);
}

internal static class SaveText
{
    private static readonly UTF8Encoding Strict = new(false, throwOnInvalidBytes: true);

    /// <returns>The text, or null when the content is not UTF-8 text.</returns>
    public static string? Decode(ReadOnlySpan<byte> content)
    {
        // Binary content is refused before a large string is made for it.
        foreach (var value in content)
        {
            if (value < 0x20 && value is not ((byte)'\t' or (byte)'\r' or (byte)'\n'))
            {
                return null;
            }
        }

        try
        {
            return Strict.GetString(content);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    public static ReadOnlyMemory<byte> WithoutMark(ReadOnlyMemory<byte> content) =>
        content.Span.StartsWith("\uFEFF"u8) ? content[3..] : content;

    /// <summary>For the formats where every value is text.</summary>
    public static bool TryNumber(ReadOnlySpan<char> text, out double number) =>
        double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out number) && double.IsFinite(number);
}
