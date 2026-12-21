using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Catalog;

/// <summary>Credentials for IGDB. Without them the catalogue is off and games are filled in by hand.</summary>
public sealed class CatalogOptions
{
    public const string Section = "Catalog";

    public string ClientId { get; set; } = string.Empty;

    public string ClientSecret { get; set; } = string.Empty;

    public bool IsEnabled => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}

public sealed class CatalogOptionsValidator : IValidateOptions<CatalogOptions>
{
    public ValidateOptionsResult Validate(string? name, CatalogOptions options) =>
        string.IsNullOrWhiteSpace(options.ClientId) == string.IsNullOrWhiteSpace(options.ClientSecret)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("Set both 'Catalog:ClientId' and 'Catalog:ClientSecret', or none.");
}
