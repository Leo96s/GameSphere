using GameSphere_backend.Features.Devices;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.WarmUp;

/// <summary>Wakes a sleeping server. Anyone may call it, so it reads nothing and says nothing.</summary>
[ApiController]
[Route("api/warm-up")]
public sealed class WarmUpController : ControllerBase
{
    [HttpGet]
    [AllowAnonymous]
    // A PC with a key that no longer works wakes the server too.
    [AllowDevice]
    [IgnoreDeviceKey]
    [EnableRateLimiting(WarmUpServiceCollectionExtensions.RateLimit)]
    public IActionResult Get()
    {
        Response.Headers.CacheControl = "no-store";
        return NoContent();
    }
}
