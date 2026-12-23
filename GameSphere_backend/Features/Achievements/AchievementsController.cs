using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GameSphere_backend.Features.Achievements;

/// <summary>The achievements, XP and level of the authenticated user. Only saves and hours can change them.</summary>
[ApiController]
[Route("api/library")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class AchievementsController(AchievementService achievements, GeneralAchievements general) : FeatureController
{
    [AllowDevice]
    [HttpGet("{gameId:int}/achievements")]
    public async Task<IActionResult> List(int gameId, CancellationToken cancellationToken) =>
        ToActionResult(await achievements.ListAsync(CurrentUserId, gameId, cancellationToken));

    [AllowDevice]
    [HttpGet("achievements/recent")]
    public async Task<IActionResult> Recent(CancellationToken cancellationToken) =>
        Ok(await achievements.ListRecentAsync(CurrentUserId, cancellationToken));

    [AllowDevice]
    [HttpGet("achievements/general")]
    public async Task<IActionResult> General(CancellationToken cancellationToken) => Ok(await general.ListAsync(CurrentUserId, cancellationToken));

    [AllowDevice]
    [HttpGet("progress")]
    public async Task<IActionResult> Progress(CancellationToken cancellationToken) =>
        Ok(await achievements.GetProgressAsync(CurrentUserId, cancellationToken));
}
