using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Saves;

/// <summary>
/// Stores the versions of each save. Changes of one user run one at a time, so that simultaneous
/// uploads cannot pass the quota or repeat a version number.
/// </summary>
public sealed class SaveFileService(
    AppDbContext context,
    ISaveStorage storage,
    SaveReaderCatalog readers,
    AchievementService achievements,
    GameKeys gameKeys,
    IOptions<SaveOptions> options,
    TimeProvider clock,
    ILogger<SaveFileService> logger)
{
    private readonly SaveOptions _options = options.Value;

    public async Task<ServiceResponse<IReadOnlyList<SaveFileDto>>> ListAsync(int userId, int gameId, CancellationToken cancellationToken)
    {
        if (!await OwnsGameAsync(userId, gameId, cancellationToken))
        {
            return GameNotFound<IReadOnlyList<SaveFileDto>>();
        }

        var saves = await context.SaveFiles.AsNoTracking()
            .Include(save => save.Metrics)
            .Where(save => save.LibraryEntryId == gameId)
            .OrderByDescending(save => save.Version)
            .ToListAsync(cancellationToken);
        return FeatureResponse.Ok<IReadOnlyList<SaveFileDto>>(saves.Select(SaveFileDto.From).ToList());
    }

    /// <summary>Reads a save to find its game, without storing it.</summary>
    public async Task<ServiceResponse<SaveIdentityDto>> IdentifyAsync(IFormFile file, CancellationToken cancellationToken) =>
        await FindProblemAsync<SaveIdentityDto>(file, cancellationToken)
        ?? FeatureResponse.Ok(SaveIdentityDto.From(await ReadAsync(file, cancellationToken)));

    public async Task<ServiceResponse<UploadedSaveDto>> UploadAsync(
        int userId, int gameId, IFormFile file, DateTimeOffset? modifiedAt, CancellationToken cancellationToken)
    {
        if (!await OwnsGameAsync(userId, gameId, cancellationToken))
        {
            return GameNotFound<UploadedSaveDto>();
        }

        if (await FindProblemAsync<UploadedSaveDto>(file, cancellationToken) is { } problem)
        {
            return problem;
        }

        SaveReading? reading;
        string? unread;
        await using (var content = file.OpenReadStream())
        {
            (reading, unread) = await readers.ReadWithReasonAsync(content, cancellationToken);
        }

        var key = Guid.NewGuid();
        await using (var content = file.OpenReadStream())
        {
            await storage.WriteAsync(key, content, cancellationToken);
        }

        var stored = false;
        try
        {
            var response = await RegisterAsync(userId, gameId, file, key, reading, unread, Plausible(modifiedAt), cancellationToken);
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

    public async Task<ServiceResponse<SaveContent>> OpenAsync(int userId, int gameId, int saveId, CancellationToken cancellationToken)
    {
        var save = await OwnedSaves(userId, gameId).AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == saveId, cancellationToken);
        if (save is null)
        {
            return SaveNotFound<SaveContent>();
        }

        if (storage.OpenRead(save.StorageKey) is { } content)
        {
            return FeatureResponse.Ok(new SaveContent(content, save.FileName));
        }

        logger.LogError("The content of save {SaveId} is missing from the storage.", save.Id);
        return SaveNotFound<SaveContent>();
    }

    public async Task<ServiceResponse<bool>> DeleteAsync(int userId, int gameId, int saveId, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        var save = await OwnedSaves(userId, gameId).SingleOrDefaultAsync(candidate => candidate.Id == saveId, cancellationToken);
        if (save is null)
        {
            return SaveNotFound<bool>();
        }

        // The file goes first: if anything fails the record stays and the deletion can be repeated.
        storage.Delete(save.StorageKey);
        context.SaveFiles.Remove(save);
        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return FeatureResponse.Ok(true);
    }

    /// <summary>Removes a game with its saves, hours, review and image.</summary>
    public async Task<ServiceResponse<bool>> DeleteGameAsync(int userId, int gameId, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        if (!await OwnsGameAsync(userId, gameId, cancellationToken))
        {
            return GameNotFound<bool>();
        }

        var keys = await context.SaveFiles.Where(save => save.LibraryEntryId == gameId).Select(save => save.StorageKey).ToListAsync(cancellationToken);
        keys.ForEach(storage.Delete);
        var cover = await context.LibraryEntries.Where(entry => entry.Id == gameId).Select(entry => entry.CoverKey).SingleAsync(cancellationToken);
        if (cover is { } coverKey)
        {
            storage.Delete(coverKey);
        }

        await context.LibraryEntries.Where(entry => entry.Id == gameId && entry.UserId == userId).ExecuteDeleteAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return FeatureResponse.Ok(true);
    }

    public async Task<StorageDto> GetStorageAsync(int userId, CancellationToken cancellationToken)
    {
        var games = await context.LibraryEntries
            .Where(entry => entry.UserId == userId)
            .Select(entry => new
            {
                entry.Id,
                entry.Title,
                Bytes = (entry.CoverSizeBytes ?? 0) + context.SaveFiles.Where(save => save.LibraryEntryId == entry.Id).Sum(save => save.SizeBytes),
            })
            .Where(game => game.Bytes > 0)
            .OrderByDescending(game => game.Bytes)
            .ToListAsync(cancellationToken);

        return new StorageDto(
            games.Sum(game => game.Bytes),
            await GetQuotaAsync(userId, cancellationToken),
            games.Select(game => new GameStorageDto(game.Id, game.Title, game.Bytes)).ToList());
    }

    private async Task<ServiceResponse<UploadedSaveDto>> RegisterAsync(
        int userId, int gameId, IFormFile file, Guid key, SaveReading? reading, string? unread, DateTime? modifiedAt,
        CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        var entry = await context.LibraryEntries.SingleOrDefaultAsync(candidate => candidate.Id == gameId && candidate.UserId == userId, cancellationToken);
        if (entry is null)
        {
            return GameNotFound<UploadedSaveDto>();
        }

        // A page of this game whose saves were read as an unknown one, before its reader existed, accepts it.
        var wasUnknown = achievements.IsOtherGame(entry, reading);
        if (wasUnknown && (achievements.HasKnownGame(entry) || gameKeys.FromTitle(entry.Title) != reading!.ReaderId))
        {
            return FeatureResponse.Fail<UploadedSaveDto>("Conflict", "save_other_game");
        }

        var replaced = await context.SaveFiles
            .Where(save => save.LibraryEntryId == gameId)
            .OrderByDescending(save => save.Version)
            .Skip(_options.MaxVersions - 1)
            .ToListAsync(cancellationToken);
        var used = await GetUsedBytesAsync(userId, cancellationToken);
        if (used - replaced.Sum(save => save.SizeBytes) + file.Length > await GetQuotaAsync(userId, cancellationToken))
        {
            return FeatureResponse.Fail<UploadedSaveDto>("Conflict", "storage_full");
        }

        if (wasUnknown)
        {
            await achievements.LeaveUnknownGameAsync(entry, cancellationToken);
        }

        reading = await achievements.LimitAsync(entry, reading, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        entry.LastSaveVersion++;
        entry.UpdatedAt = now;
        var save = new SaveFile
        {
            LibraryEntryId = gameId,
            Version = entry.LastSaveVersion,
            FileName = SaveFileInspector.DisplayName(file.FileName),
            StorageKey = key,
            SizeBytes = file.Length,
            UploadedAt = now,
            ReaderId = reading?.ReaderId,
            // A reading that the limits left empty has nothing to count.
            UnreadReason = reading is null ? unread ?? Readers.UnreadReason.Nothing : null,
            FileModifiedAt = modifiedAt,
            ReadRevision = SaveReaderCatalog.RevisionOf(reading),
            Metrics = reading?.Metrics.Select(metric => new SaveMetric { Key = metric.Key, Value = metric.Value }).ToList() ?? [],
        };
        context.SaveFiles.RemoveRange(replaced);
        context.SaveFiles.Add(save);
        await context.SaveChangesAsync(cancellationToken);
        var unlocked = await achievements.ApplyAsync(entry, reading, save, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        DeleteReplaced(replaced);
        return FeatureResponse.Ok(new UploadedSaveDto(SaveFileDto.From(save), unlocked));
    }

    /// <summary>A date from the future or from before games kept saves says nothing about when it was made.</summary>
    private DateTime? Plausible(DateTimeOffset? modifiedAt) =>
        modifiedAt is { Year: >= 1990 } date && date <= clock.GetUtcNow().AddMinutes(5) ? date.UtcDateTime : null;

    /// <returns>Why the file cannot be accepted, or null when it can.</returns>
    private async Task<ServiceResponse<T>?> FindProblemAsync<T>(IFormFile file, CancellationToken cancellationToken)
    {
        if (file.Length > _options.MaxFileBytes)
        {
            return FeatureResponse.Fail<T>("TooLarge", "save_too_large");
        }

        if (file.Length == 0)
        {
            return FeatureResponse.Fail<T>("BadRequest", "save_empty");
        }

        return await SaveFileInspector.IsRefusedAsync(file, cancellationToken) ? FeatureResponse.Fail<T>("BadRequest", "save_type") : null;
    }

    private async Task<SaveReading?> ReadAsync(IFormFile file, CancellationToken cancellationToken)
    {
        await using var content = file.OpenReadStream();
        return await readers.ReadAsync(content, cancellationToken);
    }

    /// <summary>The new version is already stored, so a failure here is logged and does not fail the upload.</summary>
    private void DeleteReplaced(List<SaveFile> replaced)
    {
        foreach (var save in replaced)
        {
            try
            {
                storage.Delete(save.StorageKey);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                logger.LogError(exception, "The file {StorageKey} of a replaced save could not be deleted.", save.StorageKey);
            }
        }
    }

    /// <summary>Saves and images share the quota.</summary>
    internal async Task<long> GetUsedBytesAsync(int userId, CancellationToken cancellationToken) =>
        await context.SaveFiles.Where(save => save.LibraryEntry!.UserId == userId).SumAsync(save => save.SizeBytes, cancellationToken)
        + await context.LibraryEntries.Where(entry => entry.UserId == userId).SumAsync(entry => entry.CoverSizeBytes ?? 0, cancellationToken);

    internal async Task<long> GetQuotaAsync(int userId, CancellationToken cancellationToken) =>
        await context.Users.Where(user => user.Id == userId).Select(user => user.StorageQuotaBytes).SingleAsync(cancellationToken)
        ?? _options.DefaultQuotaBytes;

    private Task<bool> OwnsGameAsync(int userId, int gameId, CancellationToken cancellationToken) =>
        context.LibraryEntries.AnyAsync(entry => entry.Id == gameId && entry.UserId == userId, cancellationToken);

    private IQueryable<SaveFile> OwnedSaves(int userId, int gameId) =>
        context.SaveFiles.Where(save => save.LibraryEntryId == gameId && save.LibraryEntry!.UserId == userId);

    private static ServiceResponse<T> GameNotFound<T>() => FeatureResponse.Fail<T>("NotFound", "game_not_found");

    private static ServiceResponse<T> SaveNotFound<T>() => FeatureResponse.Fail<T>("NotFound", "save_not_found");
}
