using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.PlaySessions;

/// <summary>The time that the app of a PC saw a game open.</summary>
[ApiController]
[Route("api/library")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class PlaySessionsController(PlaySessionService sessions) : FeatureController
{
    /// <summary>Sent when the game opens, every few minutes and when it closes, always with the whole time.</summary>
    [HttpPut("{gameId:int}/sessions/{key:guid}")]
    [AllowDevice]
    [EnableRateLimiting(PlaySessionsServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> Report(int gameId, Guid key, [FromBody] PlaySessionRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await sessions.ReportAsync(
            CurrentUserId, gameId, key, request.StartedAt!.Value.UtcDateTime, request.Minutes!.Value, cancellationToken));
}
