using System.ComponentModel.DataAnnotations;
using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.Catalog;

/// <summary>Finds the public details of a game, to fill in a new library entry.</summary>
[ApiController]
[Route("api/catalog")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class CatalogController(CatalogService catalog) : FeatureController
{
    [HttpGet("games")]
    [AllowDevice]
    [EnableRateLimiting(CatalogServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> Search(
        [FromQuery, Required, StringLength(LibraryEntry.MaxTitleLength), RegularExpression(@"[^\0]*")] string title,
        CancellationToken cancellationToken) =>
        ToActionResult(await catalog.SearchAsync(title, cancellationToken));
}
