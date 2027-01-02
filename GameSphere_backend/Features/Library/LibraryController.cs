using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Devices;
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
    [AllowDevice]
    public async Task<IActionResult> List([FromQuery] LibraryQuery query, CancellationToken cancellationToken) =>
        Ok(await library.ListAsync(CurrentUserId, query, cancellationToken));

    [HttpGet("{id:int}")]
    [AllowDevice]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken) =>
        ToActionResult(await library.GetAsync(CurrentUserId, id, cancellationToken));

    // It can ask the catalogue for the chosen game, so it shares its limit.
    [HttpPost]
    [AllowDevice]
    [EnableRateLimiting(CatalogServiceCollectionExtensions.RateLimit)]
    public async Task<IActionResult> Create([FromBody] LibraryEntryRequest request, CancellationToken cancellationToken)
    {
        var response = await library.CreateAsync(CurrentUserId, request, cancellationToken);
        return response.Success
            ? CreatedAtAction(nameof(Get), new { id = response.Data!.Id }, response.Data)
            : ToProblem(response);
    }

    [HttpPut("{id:int}/status")]
    [AllowDevice]
    public async Task<IActionResult> SetStatus(int id, [FromBody] SetStatusRequest request,
        [ModelBinder(typeof(ChangedAtBinder))] DateTime? changedAt, CancellationToken cancellationToken) =>
        ToActionResult(await library.SetStatusAsync(CurrentUserId, id, request.Status!.Value, changedAt, cancellationToken));

    [HttpPut("{id:int}/color")]
    [AllowDevice]
    public async Task<IActionResult> SetColor(int id, [FromBody] SetColorRequest request,
        [ModelBinder(typeof(ChangedAtBinder))] DateTime? changedAt, CancellationToken cancellationToken) =>
        ToActionResult(await library.SetColorAsync(CurrentUserId, id, request.Color!.Value, changedAt, cancellationToken));

    [HttpPut("{id:int}/review")]
    [AllowDevice]
    public async Task<IActionResult> SetReview(int id, [FromBody] ReviewRequest request,
        [ModelBinder(typeof(ChangedAtBinder))] DateTime? changedAt, CancellationToken cancellationToken) =>
        ToActionResult(await library.SetReviewAsync(CurrentUserId, id, request.Score!.Value, request.Text, changedAt, cancellationToken));

    [HttpDelete("{id:int}/review")]
    [AllowDevice]
    public async Task<IActionResult> DeleteReview(int id,
        [ModelBinder(typeof(ChangedAtBinder))] DateTime? changedAt, CancellationToken cancellationToken) =>
        ToActionResult(await library.DeleteReviewAsync(CurrentUserId, id, changedAt, cancellationToken));

    [HttpPut("{id:int}/hours")]
    [AllowDevice]
    public async Task<IActionResult> SetHours(int id, [FromBody] SetPlayTimeRequest request,
        [ModelBinder(typeof(ChangedAtBinder))] DateTime? changedAt, CancellationToken cancellationToken) =>
        ToActionResult(await playTime.SetAsync(CurrentUserId, id, request.Minutes!.Value, changedAt, cancellationToken));

    [HttpPut("{id:int}/hours/source")]
    [AllowDevice]
    public async Task<IActionResult> SelectHours(int id, [FromBody] SelectPlayTimeRequest request,
        [ModelBinder(typeof(ChangedAtBinder))] DateTime? changedAt, CancellationToken cancellationToken) =>
        ToActionResult(await playTime.SelectAsync(CurrentUserId, id, request.Source!.Value, changedAt, cancellationToken));

    [HttpPost("{id:int}/hours/import")]
    [AllowDevice]
    [RequestSizeLimit(ImportRequestLimit)]
    public async Task<IActionResult> ImportHours(int id, IFormFile file, CancellationToken cancellationToken) =>
        ToActionResult(await playTime.ImportAsync(CurrentUserId, id, file, cancellationToken));
}
