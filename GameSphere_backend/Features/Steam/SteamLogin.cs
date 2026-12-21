using System.Globalization;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Steam;

/// <summary>
/// Proves that a user owns a Steam account, with OpenID 2.0. The user signs in on the Steam site,
/// so the password never passes through here.
/// </summary>
public sealed partial class SteamLogin(SteamClient client, IOptions<SteamOptions> options, IDataProtectionProvider protection)
{
    private const string OpenId = "http://specs.openid.net/auth/2.0";
    private const string AnyAccount = OpenId + "/identifier_select";
    private static readonly TimeSpan TimeToAnswer = TimeSpan.FromMinutes(15);
    private static readonly string[] SignedFields = ["op_endpoint", "claimed_id", "identity", "return_to", "response_nonce"];

    // Ties the answer to who asked, so nobody can make another user link the wrong account.
    private readonly ITimeLimitedDataProtector _states = protection.CreateProtector("GameSphere.SteamLogin").ToTimeLimitedDataProtector();

    public string CreateAddress(int userId) => QueryHelpers.AddQueryString(SteamClient.LoginAddress, new Dictionary<string, string?>
    {
        ["openid.ns"] = OpenId,
        ["openid.mode"] = "checkid_setup",
        ["openid.identity"] = AnyAccount,
        ["openid.claimed_id"] = AnyAccount,
        ["openid.realm"] = Site,
        ["openid.return_to"] = ReturnAddress(_states.Protect(userId.ToString(CultureInfo.InvariantCulture), TimeToAnswer)),
    });

    /// <summary>The Steam identifier in the answer, or null when the answer cannot be trusted.</summary>
    public async Task<string?> ReadAnswerAsync(int userId, IReadOnlyDictionary<string, string> answer, CancellationToken cancellationToken)
    {
        var state = answer.GetValueOrDefault("state") ?? string.Empty;
        var signed = (answer.GetValueOrDefault("openid.signed") ?? string.Empty).Split(',');
        var account = ClaimedId().Match(answer.GetValueOrDefault("openid.claimed_id") ?? string.Empty);
        var isExpected = IsStateOf(userId, state)
            && answer.GetValueOrDefault("openid.mode") == "id_res"
            && answer.GetValueOrDefault("openid.op_endpoint") == SteamClient.LoginAddress
            && answer.GetValueOrDefault("openid.return_to") == ReturnAddress(state)
            && answer.GetValueOrDefault("openid.identity") == answer.GetValueOrDefault("openid.claimed_id")
            && account.Success
            && SignedFields.All(signed.Contains);
        if (!isExpected)
        {
            return null;
        }

        var fields = answer.Where(field => field.Key.StartsWith("openid.", StringComparison.Ordinal)).ToDictionary();
        return await client.ConfirmLoginAsync(fields, cancellationToken) ? account.Groups[1].Value : null;
    }

    private string Site => options.Value.SiteUrl.TrimEnd('/');

    private string ReturnAddress(string state) => $"{Site}/profile/steam?state={state}";

    private bool IsStateOf(int userId, string state)
    {
        try
        {
            return _states.Unprotect(state) == userId.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            // Changed, expired, or made before the server restarted.
            return false;
        }
    }

    [GeneratedRegex(@"\Ahttps?://steamcommunity\.com/openid/id/([0-9]{17})\z")]
    private static partial Regex ClaimedId();
}
