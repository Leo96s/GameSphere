using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Saves.Readers;

/// <summary>
/// The key of the encrypted part of the saves of Red Dead Redemption 2. It is a private setting of the server; without
/// it only the completion, which is in the title, is read.
/// </summary>
public sealed class RedDeadRedemption2Options
{
    public const string Section = "Saves:RedDeadRedemption2";

    private const int KeyCharacters = 64;

    /// <summary>64 hexadecimal characters.</summary>
    public string? Key { get; set; } = string.Empty;

    /// <returns>The bytes of the key, or null when it is empty or badly written.</returns>
    public byte[]? KeyBytes()
    {
        return Key?.Trim() is { Length: KeyCharacters } key && key.All(char.IsAsciiHexDigit) ? Convert.FromHexString(key) : null;
    }
}

/// <summary>A badly written key only warns, without showing it: the application must start without it.</summary>
public sealed class RedDeadRedemption2OptionsValidator(ILogger<RedDeadRedemption2OptionsValidator> logger)
    : IValidateOptions<RedDeadRedemption2Options>
{
    public ValidateOptionsResult Validate(string? name, RedDeadRedemption2Options options)
    {
        if (!string.IsNullOrWhiteSpace(options.Key) && options.KeyBytes() is null)
        {
            logger.LogWarning(
                "'{Section}:Key' is not 64 hexadecimal characters. Only the completion of Red Dead Redemption 2 saves is read.",
                RedDeadRedemption2Options.Section);
        }

        return ValidateOptionsResult.Success;
    }
}
