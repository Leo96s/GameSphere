using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;

namespace GameSphere_backend.Features.Devices;

/// <summary>The codes and keys of the PCs. None of them is ever stored or logged.</summary>
public static class DeviceSecrets
{
    private const string KeyPrefix = "gsd_";
    private const int RandomBytes = 32;
    private const int UserCodeLength = 8;
    // Without vowels, so that a code cannot spell a word.
    private const string UserCodeLetters = "BCDFGHJKLMNPQRSTVWXZ";

    public static string NewDeviceCode() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(RandomBytes));

    public static string NewKey() => KeyPrefix + NewDeviceCode();

    public static string NewUserCode() => RandomNumberGenerator.GetString(UserCodeLetters, UserCodeLength);

    public static string Show(string userCode) => $"{userCode[..(UserCodeLength / 2)]}-{userCode[(UserCodeLength / 2)..]}";

    /// <summary>Accepts lower case and no hyphen. Null when it cannot be a code.</summary>
    public static string? ReadUserCode(string typed)
    {
        var code = typed.Replace("-", string.Empty).ToUpperInvariant();
        return code.Length == UserCodeLength && code.All(UserCodeLetters.Contains) ? code : null;
    }

    // Random values of this size need no slow hash.
    public static string Hash(string secret) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(secret)));
}
