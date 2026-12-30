using GameSphere_backend.Authorization;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Features.Shared;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace GameSphere_backend.Features.Saves;

/// <summary>The saves of the authenticated user.</summary>
[ApiController]
[Route("api/library")]
[Authorize(Policy = ActiveUserRequirement.PolicyName)]
public sealed class SaveFilesController(SaveFileService saves) : FeatureController
{
    /// <summary>Room for the multipart headers around the largest save. Nginx has the same limit.</summary>
    public const int RequestLimit = 51 * 1024 * 1024;

    [HttpGet("storage")]
    [AllowDevice]
    public async Task<IActionResult> Storage(CancellationToken cancellationToken) =>
        Ok(await saves.GetStorageAsync(CurrentUserId, cancellationToken));

    [HttpDelete("{gameId:int}")]
    [AllowDevice]
    [EnableRateLimiting(SavesServiceCollectionExtensions.RemovalRateLimit)]
    public async Task<IActionResult> DeleteGame(int gameId, CancellationToken cancellationToken) =>
        ToNoContent(await saves.DeleteGameAsync(CurrentUserId, gameId, cancellationToken));

    [HttpPost("identify-save")]
    [AllowDevice]
    [RequestSizeLimit(RequestLimit)]
    [EnableRateLimiting(SavesServiceCollectionExtensions.UploadRateLimit)]
    public async Task<IActionResult> Identify(IFormFile file, CancellationToken cancellationToken) =>
        ToActionResult(await saves.IdentifyAsync(file, cancellationToken));

    [HttpGet("{gameId:int}/saves")]
    [AllowDevice]
    public async Task<IActionResult> List(int gameId, CancellationToken cancellationToken) =>
        ToActionResult(await saves.ListAsync(CurrentUserId, gameId, cancellationToken));

    [HttpPost("{gameId:int}/saves")]
    [AllowDevice]
    [RequestSizeLimit(RequestLimit)]
    [EnableRateLimiting(SavesServiceCollectionExtensions.UploadRateLimit)]
    public async Task<IActionResult> Upload(
        int gameId, IFormFile file, [FromForm] DateTimeOffset? modifiedAt, CancellationToken cancellationToken)
    {
        var response = await saves.UploadAsync(CurrentUserId, gameId, file, modifiedAt, cancellationToken);
        return response.Success
            ? CreatedAtAction(nameof(Download), new { gameId, saveId = response.Data!.Id }, response.Data)
            : ToProblem(response);
    }

    /// <summary>Always answers an attachment of unknown type, so the browser never opens a save as a page.</summary>
    [HttpGet("{gameId:int}/saves/{saveId:int}/content")]
    [AllowDevice]
    [EnableRateLimiting(SavesServiceCollectionExtensions.DownloadRateLimit)]
    public async Task<IActionResult> Download(int gameId, int saveId, CancellationToken cancellationToken)
    {
        var response = await saves.OpenAsync(CurrentUserId, gameId, saveId, cancellationToken);
        if (!response.Success)
        {
            return ToProblem(response);
        }

        Response.Headers.XContentTypeOptions = "nosniff";
        Response.Headers.CacheControl = "private, no-store";
        return File(response.Data!.Content, "application/octet-stream", response.Data.FileName);
    }

    [HttpDelete("{gameId:int}/saves/{saveId:int}")]
    [AllowDevice]
    [EnableRateLimiting(SavesServiceCollectionExtensions.RemovalRateLimit)]
    public async Task<IActionResult> Delete(int gameId, int saveId, CancellationToken cancellationToken) =>
        ToNoContent(await saves.DeleteAsync(CurrentUserId, gameId, saveId, cancellationToken));
}
