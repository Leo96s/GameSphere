using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.StoreHours;

/// <summary>The hours that the stores count, read by the app of a PC.</summary>
[ApiController]
[Route("api/library")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class StoreHoursController(StoreHoursService storeHours) : FeatureController
{
    [HttpPut("{id:int}/store-hours")]
    [AllowDevice]
    [EnableRateLimiting(StoreHoursServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> Set(int id, [FromBody] StoreHoursRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await storeHours.SetAsync(
            CurrentUserId, id, request.Store!.Value, request.Minutes!.Value, request.SteamAppId, cancellationToken));

    [HttpDelete("store-hours/epic")]
    [AllowDevice]
    [EnableRateLimiting(StoreHoursServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> RemoveEpic(CancellationToken cancellationToken)
    {
        await storeHours.RemoveEpicAsync(CurrentUserId, cancellationToken);
        return NoContent();
    }
}
