using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Shared;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Saves;

/// <summary>Reads again the saves that were read before the current readers existed.</summary>
public sealed class SaveRereader(
    AppDbContext context,
    ISaveStorage storage,
    SaveReaderCatalog readers,
    AchievementService achievements,
    ILogger<SaveRereader> logger)
{
    private const int BatchSize = 50;

    public async Task RereadOutdatedAsync(CancellationToken cancellationToken)
    {
        var lastId = 0;
        while (true)
        {
            var batch = await context.SaveFiles.AsNoTracking()
                .Where(save => save.Id > lastId && save.ReadRevision < SaveReaderCatalog.Revision)
                .OrderBy(save => save.Id)
                .Select(save => new { save.Id, save.StorageKey, save.LibraryEntry!.UserId })
                .Take(BatchSize)
                .ToListAsync(cancellationToken);
            if (batch.Count == 0)
            {
                return;
            }

            foreach (var save in batch)
            {
                await RereadAsync(save.Id, save.UserId, save.StorageKey, cancellationToken);
            }

            lastId = batch[^1].Id;
        }
    }

    private async Task RereadAsync(int saveId, int userId, Guid storageKey, CancellationToken cancellationToken)
    {
        await using var content = storage.OpenRead(storageKey);
        if (content is null)
        {
            // What was read before is still true, so it stays.
            logger.LogError("The content of save {SaveId} is missing from the storage.", saveId);
            return;
        }

        var (reading, unread) = await readers.ReadWithReasonAsync(content, cancellationToken);
        var revision = SaveReaderCatalog.RevisionOf(reading);
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        // Without the key less is read than what may be stored, so the old reading stays until the key is there.
        if (reading is { AwaitsKey: true } && await context.SaveFiles.AnyAsync(
            save => save.Id == saveId && save.ReaderId == reading.ReaderId && save.Metrics.Any(), cancellationToken))
        {
            return;
        }

        var entry = await context.SaveFiles.AsNoTracking().Where(save => save.Id == saveId)
            .Select(save => save.LibraryEntry!).SingleOrDefaultAsync(cancellationToken);
        if (entry is null)
        {
            // Deleted by its owner in the meantime.
            return;
        }

        reading = await achievements.LimitAsync(entry, reading, cancellationToken);
        // A new reading that finds nothing does not remove what an older one found.
        if ((reading is null || reading.Metrics.Count == 0)
            && await context.SaveMetrics.AnyAsync(metric => metric.SaveFileId == saveId, cancellationToken))
        {
            await context.SaveFiles.Where(save => save.Id == saveId)
                .ExecuteUpdateAsync(set => set.SetProperty(save => save.ReadRevision, revision), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return;
        }

        var updated = await context.SaveFiles.Where(save => save.Id == saveId).ExecuteUpdateAsync(set => set
            .SetProperty(save => save.ReaderId, reading == null ? null : reading.ReaderId)
            .SetProperty(save => save.UnreadReason, reading == null ? unread ?? Readers.UnreadReason.Nothing : null)
            .SetProperty(save => save.ReadRevision, revision), cancellationToken);
        if (updated == 0)
        {
            // Deleted by its owner since the check above.
            return;
        }

        await context.SaveMetrics.Where(metric => metric.SaveFileId == saveId).ExecuteDeleteAsync(cancellationToken);
        context.SaveMetrics.AddRange((reading?.Metrics ?? new Dictionary<string, long>())
            .Select(metric => new SaveMetric { SaveFileId = saveId, Key = metric.Key, Value = metric.Value }));
        await context.SaveChangesAsync(cancellationToken);
        await UpdateAchievementsAsync(saveId, reading, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        context.ChangeTracker.Clear();
    }

    private async Task UpdateAchievementsAsync(int saveId, SaveReading? reading, CancellationToken cancellationToken)
    {
        var save = await context.SaveFiles.Include(candidate => candidate.LibraryEntry).SingleAsync(candidate => candidate.Id == saveId, cancellationToken);
        var entry = save.LibraryEntry!;
        if (achievements.IsOtherGame(entry, reading))
        {
            if (achievements.HasKnownGame(entry))
            {
                // Stored before saves of another game were refused.
                return;
            }

            await achievements.LeaveUnknownGameAsync(entry, cancellationToken);
        }

        await achievements.ApplyAsync(entry, reading, save, cancellationToken);
    }
}
