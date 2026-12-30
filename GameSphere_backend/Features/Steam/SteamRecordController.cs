using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.Steam;

/// <summary>What the record that a game keeps on a PC says was earned, sent by the app of that PC.</summary>
[ApiController]
[Route("api/library")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class SteamRecordController(SteamRecordService records) : FeatureController
{
    // 500 names of 128 characters with their dates fit with room to spare.
    private const int MaxBodyBytes = 128 * 1024;

    [HttpPut("{id:int}/steam-record")]
    [AllowDevice]
    [EnableRateLimiting(SteamRecordService.RateLimit)]
    [RequestSizeLimit(MaxBodyBytes)]
    public async Task<IActionResult> Set(int id, [FromBody] SteamRecordRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await records.SetAsync(CurrentUserId, id, request, cancellationToken));
}
