using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.RocketLeague;

/// <summary>The matches that the app of a PC saw, and the totals that the owner types.</summary>
[ApiController]
[Route("api/library")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class RocketLeagueController(RocketLeagueService rocketLeague) : FeatureController
{
    private const int BodyLimit = 4 * 1024;

    [HttpPut("{gameId:int}/matches/{key:guid}")]
    [AllowDevice]
    [EnableRateLimiting(RocketLeagueServiceCollectionExtensions.RateLimit)]
    [RequestSizeLimit(BodyLimit)]
    public async Task<IActionResult> Report(int gameId, Guid key, [FromBody] RocketLeagueMatchRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await rocketLeague.ReportAsync(CurrentUserId, gameId, key, request, cancellationToken));

    [HttpPut("{gameId:int}/career")]
    [AllowDevice]
    [EnableRateLimiting(RocketLeagueServiceCollectionExtensions.RateLimit)]
    [RequestSizeLimit(BodyLimit)]
    public async Task<IActionResult> WriteCareer(int gameId, [FromBody] RocketLeagueCareerRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await rocketLeague.WriteCareerAsync(CurrentUserId, gameId, request, cancellationToken));
}
