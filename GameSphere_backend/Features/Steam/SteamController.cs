using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.Steam;

/// <summary>The Steam account of the authenticated user.</summary>
[ApiController]
[Route("api/steam")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class SteamController(SteamService steam, SteamImporter importer) : FeatureController
{
    private const int MaxAnswerBytes = 8 * 1024;

    [HttpGet]
    [AllowDevice]
    public async Task<IActionResult> Status(CancellationToken cancellationToken) => Ok(await steam.GetStatusAsync(CurrentUserId, cancellationToken));

    [HttpDelete]
    public async Task<IActionResult> Unlink(CancellationToken cancellationToken)
    {
        await steam.UnlinkAsync(CurrentUserId, cancellationToken);
        return NoContent();
    }

    [HttpPost("link")]
    public IActionResult StartLink() => ToActionResult(steam.StartLink(CurrentUserId));

    /// <summary>Receives what Steam added to the address when it sent the user back.</summary>
    [HttpPost("link/confirm")]
    [RequestSizeLimit(MaxAnswerBytes)]
    [EnableRateLimiting(SteamServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> ConfirmLink([FromBody] Dictionary<string, string> answer, CancellationToken cancellationToken) =>
        ToNoContent(await steam.ConfirmLinkAsync(CurrentUserId, answer, cancellationToken));

    [HttpPost("sync")]
    [AllowDevice]
    [EnableRateLimiting(SteamServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> Sync(CancellationToken cancellationToken) => ToActionResult(await steam.SyncAsync(
        CurrentUserId, asked: !User.HasClaim(claim => claim.Type == DeviceAuthentication.DeviceIdClaim), cancellationToken));

    [HttpGet("games")]
    [AllowDevice]
    [EnableRateLimiting(SteamServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> Games(CancellationToken cancellationToken) => ToActionResult(await steam.ListGamesAsync(CurrentUserId, cancellationToken));

    [HttpPost("import")]
    [AllowDevice]
    [EnableRateLimiting(SteamServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> Import([FromBody] SteamImportRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await importer.ImportAsync(CurrentUserId, request.AppIds!, cancellationToken));

    [HttpPut("games/{appId:int}/library/{gameId:int}")]
    [AllowDevice]
    [EnableRateLimiting(SteamServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> ChooseGame(int appId, int gameId, CancellationToken cancellationToken) =>
        ToActionResult(await steam.ChooseGameAsync(CurrentUserId, gameId, appId, cancellationToken));
}
