using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.Features.Steam;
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

        var reading = await readers.ReadAsync(content, cancellationToken);
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        var updated = await context.SaveFiles.Where(save => save.Id == saveId).ExecuteUpdateAsync(set => set
            .SetProperty(save => save.ReaderId, reading == null ? null : reading.ReaderId)
            .SetProperty(save => save.ReadRevision, SaveReaderCatalog.Revision), cancellationToken);
        if (updated == 0)
        {
            // Deleted by its owner in the meantime.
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

            // The game has its own reader now, so it leaves the achievements of the unknown game.
            // The hour and Steam achievements do not come from saves, so they stay.
            await context.EarnedAchievements.Where(earned => earned.LibraryEntryId == entry.Id && earned.GameAchievement!.Metric != HourLadder.Metric
                && earned.GameAchievement.Metric != SteamAchievementSets.Metric).ExecuteDeleteAsync(cancellationToken);
            entry.GameKey = null;
        }

        await achievements.ApplyAsync(entry, reading, save.UploadedAt, cancellationToken);
    }
}
