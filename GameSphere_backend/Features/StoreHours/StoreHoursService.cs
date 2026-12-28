using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.StoreHours;

/// <summary>Uses the totals that the app of a PC reads from the stores.</summary>
public sealed class StoreHoursService(AppDbContext context, LibraryService library, HourAchievements hourAchievements, TimeProvider clock)
{
    public async Task<ServiceResponse<PlayTimeDto>> SetAsync(
        int userId, int gameId, HoursStore store, int minutes, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        if (await library.FindOwnedAsync(userId, gameId, cancellationToken) is not { } entry)
        {
            return FeatureResponse.Fail<PlayTimeDto>("NotFound", "game_not_found");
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
