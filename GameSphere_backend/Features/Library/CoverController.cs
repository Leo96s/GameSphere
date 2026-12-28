using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.Library;

/// <summary>The images that the authenticated user gave to their games.</summary>
[ApiController]
[Route("api/library/{id:int}/cover")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class CoverController(CoverService covers) : FeatureController
{
    /// <summary>Room for the multipart headers around the largest image. Nginx has the same limit.</summary>
    public const int RequestLimit = 6 * 1024 * 1024;

    [HttpPut]
    [AllowDevice]
    [RequestSizeLimit(RequestLimit)]
    [EnableRateLimiting(LibraryServiceCollectionExtensions.CoverUploadRateLimit)]
    public async Task<IActionResult> Upload(int id, IFormFile file, CancellationToken cancellationToken) =>
        ToActionResult(await covers.UploadAsync(CurrentUserId, id, file, cancellationToken));

    /// <summary>A new image has a new key, so the browser can keep each address for good.</summary>
    [HttpGet("{key:guid}")]
    [AllowDevice]
    [EnableRateLimiting(LibraryServiceCollectionExtensions.CoverReadRateLimit)]
    public async Task<IActionResult> Get(int id, Guid key, CancellationToken cancellationToken)
    {
        var response = await covers.OpenAsync(CurrentUserId, id, key, cancellationToken);
        if (!response.Success)
        {
            return ToProblem(response);
        }

        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "private, max-age=31536000, immutable";
        return File(response.Data!.Content, response.Data.ContentType);
    }
}
