using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.InstalledGames;

/// <summary>The games that the app found in a PC. Both can ask the catalogue, so they share its limit.</summary>
[ApiController]
[Route("api/library/installed")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class InstalledGamesController(InstalledGamesService games) : FeatureController
{
    [HttpPost("match")]
    [AllowDevice]
    [EnableRateLimiting(CatalogServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> Match([FromBody] MatchInstalledRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await games.MatchAsync(CurrentUserId, request.Games!, cancellationToken));

    [HttpPost("import")]
    [AllowDevice]
    [EnableRateLimiting(CatalogServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> Import([FromBody] ImportInstalledRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await games.ImportAsync(CurrentUserId, request.Games!, cancellationToken));
}
