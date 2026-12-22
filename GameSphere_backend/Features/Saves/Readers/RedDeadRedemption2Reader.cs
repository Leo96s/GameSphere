using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Saves.Readers;

/// <summary>
/// Reads a PC save of Red Dead Redemption 2 (<c>SRDR3*</c>). The title of the header, which is not encrypted, has the
/// completion of the game. What follows is encrypted, and its statistics are read only with the key of the server.
/// </summary>
public sealed partial class RedDeadRedemption2Reader(IOptions<RedDeadRedemption2Options> options) : ISaveReader
{
    private const int HeaderLength = 0x110;
    private const int TitleStart = 0x04;
    private const int TitleEnd = 0x104;
    private const int EncryptedBlock = 16;

    private static ReadOnlySpan<byte> Signature => [0, 0, 0, 4];

    public string GameId => "red-dead-redemption-2";

    public SaveReading? Read(ReadOnlyMemory<byte> content)
    {
        var bytes = content.Span;
        if (bytes.Length <= HeaderLength
            || (bytes.Length - HeaderLength) % EncryptedBlock != 0
            || !bytes.StartsWith(Signature)
            || Title(bytes[TitleStart..TitleEnd]) is not { } title
            || Completion(title) is not { } completion)
        {
            return null;
        }

        var key = options.Value.KeyBytes();
        var wrongKey = false;
        var statistics = key is null ? null : RedDeadRedemption2Stats.Read(bytes[HeaderLength..], key, completion, out wrongKey);
        var metrics = SaveJson.Metrics([(SaveMetricKeys.Completion, (long)completion), .. statistics ?? []]);
        return new SaveReading(GameId, "Red Dead Redemption 2", metrics, AwaitsKey: key is null || wrongKey);
    }

    /// <returns>The UTF-16 text before the first NUL, or null when it has no end.</returns>
    private static string? Title(ReadOnlySpan<byte> field)
    {
        for (var index = 0; index < field.Length; index += 2)
        {
            if (field[index] == 0 && field[index + 1] == 0)
            {
                return Encoding.Unicode.GetString(field[..index]);
            }
        }

        return null;
    }

    /// <returns>The last percentage of the title, or null when it is missing or impossible.</returns>
    private static decimal? Completion(string title) =>
        Percentage().Match(title) is { Success: true } match
        && decimal.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
        && value <= 100
            ? value
            : null;

    // From the right, because the name of a mission can have parentheses.
    [GeneratedRegex(@"\(([0-9]+(?:[.,][0-9]+)?)%\)", RegexOptions.RightToLeft)]
    private static partial Regex Percentage();
}
