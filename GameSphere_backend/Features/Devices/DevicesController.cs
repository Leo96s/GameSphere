using System.Security.Claims;
using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.Devices;

/// <summary>Links PCs to the account of the authenticated user.</summary>
[ApiController]
[Route("api/devices")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class DevicesController(DevicePairingService pairings, DeviceService devices) : FeatureController
{
    private int CurrentDeviceId => int.Parse(User.FindFirstValue(DeviceAuthentication.DeviceIdClaim)!);

    [HttpPost("pairings")]
    [AllowAnonymous]
    [EnableRateLimiting(DevicesServiceCollectionExtensions.StartRateLimit)]
    public async Task<IActionResult> Start([FromBody] StartPairingRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await pairings.StartAsync(request.Name!, request.Platform!, cancellationToken));

    [HttpPost("pairings/token")]
    [AllowAnonymous]
    [EnableRateLimiting(DevicesServiceCollectionExtensions.TokenRateLimit)]
    public async Task<IActionResult> Token([FromBody] PairingTokenRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await pairings.RedeemAsync(request.DeviceCode!, cancellationToken));

    [HttpGet("pairings/{userCode}")]
    [EnableRateLimiting(DevicesServiceCollectionExtensions.DecisionRateLimit)]
    public async Task<IActionResult> Pairing(string userCode, CancellationToken cancellationToken) =>
        ToActionResult(await pairings.GetAsync(userCode, cancellationToken));

    [HttpPost("pairings/{userCode}/approve")]
    [EnableRateLimiting(DevicesServiceCollectionExtensions.DecisionRateLimit)]
    public async Task<IActionResult> Approve(string userCode, CancellationToken cancellationToken) =>
        ToNoContent(await pairings.ApproveAsync(CurrentUserId, userCode, cancellationToken));

    [HttpPost("pairings/{userCode}/deny")]
    [EnableRateLimiting(DevicesServiceCollectionExtensions.DecisionRateLimit)]
    public async Task<IActionResult> Deny(string userCode, CancellationToken cancellationToken) =>
        ToNoContent(await pairings.DenyAsync(userCode, cancellationToken));

    [HttpGet]
    [AllowDevice]
    public async Task<IActionResult> List(CancellationToken cancellationToken) =>
        Ok(await devices.ListAsync(CurrentUserId, cancellationToken));

    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken) =>
        ToNoContent(await devices.DeleteAsync(CurrentUserId, id, cancellationToken));

    [HttpGet("current")]
    [AllowDevice]
    [Authorize(AuthenticationSchemes = DeviceAuthentication.Scheme, Policy = ActiveUserRequirement.PolicyName)]
    public async Task<IActionResult> Current(CancellationToken cancellationToken) =>
        ToActionResult(await devices.GetCurrentAsync(CurrentUserId, CurrentDeviceId, cancellationToken));

    [HttpDelete("current")]
    [AllowDevice]
    [Authorize(AuthenticationSchemes = DeviceAuthentication.Scheme, Policy = ActiveUserRequirement.PolicyName)]
    public async Task<IActionResult> DeleteCurrent(CancellationToken cancellationToken) =>
        ToNoContent(await devices.DeleteAsync(CurrentUserId, CurrentDeviceId, cancellationToken));
}
