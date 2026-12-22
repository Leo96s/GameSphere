using GameSphere_backend.Data;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Library;

public sealed record CoverContent(Stream Content, string ContentType);

/// <summary>The image that a user gives to a game. It is kept as received and counts in the quota.</summary>
public sealed class CoverService(
    AppDbContext context,
    ISaveStorage storage,
    LibraryService library,
    SaveFileService saves,
    IOptions<CoverOptions> options,
    TimeProvider clock,
    ILogger<CoverService> logger)
{
    public async Task<ServiceResponse<LibraryEntryDto>> UploadAsync(int userId, int gameId, IFormFile file, CancellationToken cancellationToken)
    {
        if (!await context.LibraryEntries.AnyAsync(entry => entry.Id == gameId && entry.UserId == userId, cancellationToken))
        {
            return LibraryService.NotFound();
        }

        if (file.Length > options.Value.MaxFileBytes)
        {
            return Fail("TooLarge", "cover_too_large");
        }

        if (file.Length == 0)
        {
            return Fail("BadRequest", "cover_empty");
        }

        if (await CoverImage.DetectAsync(file, cancellationToken) is not { } contentType)
        {
            return Fail("BadRequest", "cover_type");
        }

        var key = Guid.NewGuid();
        await using (var content = file.OpenReadStream())
        {
            await storage.WriteAsync(key, content, cancellationToken);
        }

        var stored = false;
        try
        {
            var response = await RegisterAsync(userId, gameId, key, contentType, file.Length, cancellationToken);
            stored = response.Success;
            return response;
        }
        finally
        {
            if (!stored)
            {
                storage.Delete(key);
            }
        }
    }

    /// <returns>The image, only for the owner of the game and with the key that counts now.</returns>
    public async Task<ServiceResponse<CoverContent>> OpenAsync(int userId, int gameId, Guid key, CancellationToken cancellationToken)
    {
        var contentType = await context.LibraryEntries
            .Where(entry => entry.Id == gameId && entry.UserId == userId && entry.CoverKey == key)
            .Select(entry => entry.CoverContentType)
            .SingleOrDefaultAsync(cancellationToken);
        if (contentType is null)
        {
            return FeatureResponse.Fail<CoverContent>("NotFound", "cover_not_found");
        }

        if (storage.OpenRead(key) is { } content)
        {
            return FeatureResponse.Ok(new CoverContent(content, contentType));
        }

        logger.LogError("The image of game {GameId} is missing from the storage.", gameId);
        return FeatureResponse.Fail<CoverContent>("NotFound", "cover_not_found");
    }

    private async Task<ServiceResponse<LibraryEntryDto>> RegisterAsync(
        int userId, int gameId, Guid key, string contentType, long size, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        var entry = await library.FindOwnedAsync(userId, gameId, cancellationToken);
        if (entry is null)
        {
            return LibraryService.NotFound();
        }

        var used = await saves.GetUsedBytesAsync(userId, cancellationToken);
        if (used - (entry.CoverSizeBytes ?? 0) + size > await saves.GetQuotaAsync(userId, cancellationToken))
        {
            return Fail("Conflict", "storage_full");
        }

        var replaced = entry.CoverKey;
        entry.CoverKey = key;
        entry.CoverContentType = contentType;
        entry.CoverSizeBytes = size;
        entry.UpdatedAt = clock.GetUtcNow().UtcDateTime;
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (replaced is { } old)
        {
            DeleteReplaced(old);
        }

        return FeatureResponse.Ok(LibraryEntryDto.From(entry));
    }

    /// <summary>The new image is already registered, so a failure here is logged and does not fail the upload.</summary>
    private void DeleteReplaced(Guid key)
    {
        try
        {
            storage.Delete(key);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogError(exception, "The file {StorageKey} of a replaced image could not be deleted.", key);
        }
    }

    private static ServiceResponse<LibraryEntryDto> Fail(string type, string code) => FeatureResponse.Fail<LibraryEntryDto>(type, code);
}
