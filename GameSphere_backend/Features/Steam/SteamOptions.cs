using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Steam;

/// <summary>Without a key the Steam link is off, and hours are typed or read from a file.</summary>
public sealed class SteamOptions
{
    public const string Section = "Steam";

    public string ApiKey { get; set; } = string.Empty;

    /// <summary>The address where users open the site. Steam sends them back to it.</summary>
    public string SiteUrl { get; set; } = string.Empty;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(ApiKey);
}

public sealed class SteamOptionsValidator : IValidateOptions<SteamOptions>
{
    public ValidateOptionsResult Validate(string? name, SteamOptions options) =>
        !options.IsEnabled || (Uri.TryCreate(options.SiteUrl, UriKind.Absolute, out var site) && site.Scheme is "https" or "http")
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("'Steam:SiteUrl' must be the http(s) address of the site when 'Steam:ApiKey' is set.");
}
