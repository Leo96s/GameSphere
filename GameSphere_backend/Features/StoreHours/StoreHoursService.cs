using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.StoreHours;

/// <summary>Uses the totals that the app of a PC reads from the stores.</summary>
public sealed class StoreHoursService(
    AppDbContext context, LibraryService library, CatalogService catalog, HourAchievements hourAchievements, TimeProvider clock)
{
    /// <summary>A total that needs no Steam number.</summary>
    public Task<ServiceResponse<PlayTimeDto>> SetAsync(
        int userId, int gameId, HoursStore store, int minutes, CancellationToken cancellationToken) =>
        SetAsync(userId, gameId, store, minutes, null, cancellationToken);

    /// <summary>
    /// Raises the hours of a game. <paramref name="steamAppId"/> is given with <see cref="HoursStore.SteamOfficial"/>, to be
    /// confirmed by the catalogue.
    /// </summary>
    public async Task<ServiceResponse<PlayTimeDto>> SetAsync(
        int userId, int gameId, HoursStore store, int minutes, int? steamAppId, CancellationToken cancellationToken)
    {
        // Before the lock, so that nothing of the person waits for the catalogue.
        int? confirmed = null;
        if (steamAppId is { } appId)
        {
            var confirmation = await ConfirmAsync(userId, gameId, appId, cancellationToken);
            if (!confirmation.Success)
            {
                return FeatureResponse.Fail<PlayTimeDto>(confirmation.Type!, confirmation.Message!);
            }

            confirmed = confirmation.Data;
        }

        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        if (await library.FindOwnedAsync(userId, gameId, cancellationToken) is not { } entry)
        {
            return FeatureResponse.Fail<PlayTimeDto>("NotFound", "game_not_found");
        }

        // Looked at again under the lock: the person can have chosen another game meanwhile.
        if (confirmed is not null && entry.CatalogGameId != confirmed)
        {
            return Mismatch();
        }

        var now = clock.GetUtcNow().UtcDateTime;
        entry.RaiseToStoreTime(store, minutes, now);
        // A total that was already known changes nothing, not even the date of the game.
        if (context.ChangeTracker.HasChanges())
        {
            entry.UpdatedAt = now;
            await context.SaveChangesAsync(cancellationToken);
            await hourAchievements.SyncAsync(entry.Id, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return FeatureResponse.Ok(LibraryEntryDto.From(entry).PlayTime);
    }

    /// <summary>
    /// Asks the catalogue if a Steam number is of the game of an entry of this user. The caller must not have a transaction.
    /// </summary>
    /// <returns>The catalogue game that was confirmed, which the caller compares again under its lock.</returns>
    public async Task<ServiceResponse<int>> ConfirmAsync(int userId, int gameId, int appId, CancellationToken cancellationToken)
    {
        var owned = await context.LibraryEntries.AsNoTracking()
            .Where(found => found.Id == gameId && found.UserId == userId)
            .Select(found => new { found.CatalogGameId })
            .SingleOrDefaultAsync(cancellationToken);
        if (owned is null)
        {
            return FeatureResponse.Fail<int>("NotFound", "game_not_found");
        }

        // A site without a catalogue cannot say whose the number is, and that is not the same as another game.
        if (!catalog.IsEnabled)
        {
            return FeatureResponse.Fail<int>("Unavailable", "catalog_unavailable");
        }

        if (owned.CatalogGameId is null)
        {
            return FeatureResponse.Fail<int>("BadRequest", "steam_app_mismatch");
        }

        var found = await catalog.FindBySteamAsync([appId], cancellationToken);
        if (!found.Success)
        {
            return FeatureResponse.Fail<int>(found.Type!, found.Message!);
        }

        return found.Data!.TryGetValue(appId, out var details) && details.Id == owned.CatalogGameId
            ? FeatureResponse.Ok(details.Id)
            : FeatureResponse.Fail<int>("BadRequest", "steam_app_mismatch");
    }

    private static ServiceResponse<PlayTimeDto> Mismatch() =>
        FeatureResponse.Fail<PlayTimeDto>("BadRequest", "steam_app_mismatch");

    /// <summary>For when the person unlinks Epic.</summary>
    public async Task RemoveEpicAsync(int userId, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        var entries = await context.LibraryEntries.Include(entry => entry.PlayTimes)
            .Where(entry => entry.UserId == userId
                && entry.PlayTimes.Any(record => record.Source == PlayTimeSource.Epic || record.FollowsEpic))
            .ToListAsync(cancellationToken);
        var ids = entries.Select(entry => entry.Id).ToList();
        var sessions = (await context.PlaySessions.Where(session => ids.Contains(session.LibraryEntryId)).ToListAsync(cancellationToken))
            .ToLookup(session => session.LibraryEntryId);
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var entry in entries)
        {
            entry.RemoveEpicTime(sessions[entry.Id].ToList(), now);
        }

        await context.SaveChangesAsync(cancellationToken);
        await hourAchievements.SyncUserAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
