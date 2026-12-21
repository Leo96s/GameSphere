using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.Library;

/// <summary>The library of the authenticated user.</summary>
[ApiController]
[Route("api/library")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class LibraryController(LibraryService library, PlayTimeService playTime) : FeatureController
{
    // Room for the multipart headers around the largest accepted file.
    private const int ImportRequestLimit = PlayTimeService.MaxFileBytes + 64 * 1024;

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] LibraryQuery query, CancellationToken cancellationToken) =>
        Ok(await library.ListAsync(CurrentUserId, query, cancellationToken));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken) =>
        ToActionResult(await library.GetAsync(CurrentUserId, id, cancellationToken));

    // Both can ask the catalogue for the chosen game, so they share its limit.
    [HttpPost]
    [EnableRateLimiting(CatalogServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> Create([FromBody] LibraryEntryRequest request, CancellationToken cancellationToken)
    {
        var response = await library.CreateAsync(CurrentUserId, request, cancellationToken);
        return response.Success
            ? CreatedAtAction(nameof(Get), new { id = response.Data!.Id }, response.Data)
            : ToProblem(response);
    }

    [HttpPut("{id:int}")]
    [EnableRateLimiting(CatalogServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> Update(int id, [FromBody] LibraryEntryRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await library.UpdateAsync(CurrentUserId, id, request, cancellationToken));

    [HttpPut("{id:int}/hours")]
    public async Task<IActionResult> SetHours(int id, [FromBody] SetPlayTimeRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await playTime.SetAsync(CurrentUserId, id, request.Minutes!.Value, cancellationToken));

    [HttpPut("{id:int}/hours/source")]
    public async Task<IActionResult> SelectHours(int id, [FromBody] SelectPlayTimeRequest request, CancellationToken cancellationToken) =>
        ToActionResult(await playTime.SelectAsync(CurrentUserId, id, request.Source!.Value, cancellationToken));

    [HttpPost("{id:int}/hours/import")]
    [RequestSizeLimit(ImportRequestLimit)]
    public async Task<IActionResult> ImportHours(int id, IFormFile file, CancellationToken cancellationToken) =>
        ToActionResult(await playTime.ImportAsync(CurrentUserId, id, file, cancellationToken));
}
