using GameSphere_backend.Data;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.RocketLeague;
using GameSphere_backend.Features.Shared;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Achievements;

/// <summary>
/// Keeps the hour achievements equal to the hours that count. Unlike those of a save, they are taken
/// back when the hours go down, so a typing mistake leaves no XP. Running it twice changes nothing.
/// Every sync of a user runs inside the lock of that user (<see cref="UserLock"/>), so that old hours
/// can never give back what newer hours took. <see cref="SyncAsync(int, CancellationToken)"/> and
/// <see cref="SyncUserAsync"/> expect the caller to hold that lock and own the transaction; the
/// other methods take it for each user, one transaction at a time.
/// </summary>
public sealed class HourAchievements(
    AppDbContext context, GameKeys gameKeys, RocketLeagueAchievements rocketLeague, TimeProvider clock, ILogger<HourAchievements> logger)
{
    /// <summary>A catalogue game has its own goals. Any other shares them with the games of the same title.</summary>
    public string KeyOf(int? catalogGameId, string title) => catalogGameId is { } id ? $"igdb:{id}" : gameKeys.FromTitle(title);

    /// <summary>The caller must hold the lock of the owner of the entry.</summary>
    public Task SyncAsync(int entryId, CancellationToken cancellationToken) =>
        SyncEntriesAsync(context.LibraryEntries.Where(entry => entry.Id == entryId), cancellationToken);

    /// <summary>The caller must hold the lock of the user.</summary>
    public Task SyncUserAsync(int userId, CancellationToken cancellationToken) =>
        SyncEntriesAsync(context.LibraryEntries.Where(entry => entry.UserId == userId), cancellationToken);

    /// <summary>Takes the lock of each user by itself, so the caller must not hold any.</summary>
    public async Task SyncGamesAsync(IReadOnlyCollection<int> catalogGameIds, CancellationToken cancellationToken)
    {
        IQueryable<LibraryEntry> Games(int userId) =>
            context.LibraryEntries.Where(entry => entry.UserId == userId && entry.CatalogGameId != null && catalogGameIds.Contains(entry.CatalogGameId.Value));

        var userIds = await context.LibraryEntries.AsNoTracking()
            .Where(entry => entry.CatalogGameId != null && catalogGameIds.Contains(entry.CatalogGameId.Value))
            .Select(entry => entry.UserId).Distinct().OrderBy(id => id).ToListAsync(cancellationToken);
        foreach (var userId in userIds)
        {
            await SyncLockedAsync(userId, Games, cancellationToken);
        }
    }

    /// <summary>Takes the lock of each user by itself, so the caller must not hold any.</summary>
    public async Task SyncAllAsync(CancellationToken cancellationToken)
    {
        var userIds = await context.LibraryEntries.AsNoTracking().Select(entry => entry.UserId).Distinct().OrderBy(id => id).ToListAsync(cancellationToken);
        foreach (var userId in userIds)
        {
            await SyncLockedAsync(userId, id => context.LibraryEntries.Where(entry => entry.UserId == id), cancellationToken);
        }
    }

    /// <summary>One user failing is logged and does not stop the others.</summary>
    private async Task SyncLockedAsync(int userId, Func<int, IQueryable<LibraryEntry>> entriesOf, CancellationToken cancellationToken)
    {
        try
        {
            await using var transaction = await context.LockUserAsync(userId, cancellationToken);
            await SyncEntriesAsync(entriesOf(userId), cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Only the internal id is logged. The next hourly run tries this user again.
            logger.LogError(exception, "The hour achievements of user {UserId} could not be updated.", userId);
            context.ChangeTracker.Clear();
        }
    }

    private async Task SyncEntriesAsync(IQueryable<LibraryEntry> entries, CancellationToken cancellationToken)
    {
        var batch = await entries.AsNoTracking()
            .OrderBy(entry => entry.Id)
            .Select(entry => new EntryHours(
                entry.Id,
                entry.Title,
                entry.CatalogGame,
                entry.PlayTimes.Where(record => record.Source == entry.SelectedPlayTimeSource).Sum(record => record.Minutes) / 60))
            .ToListAsync(cancellationToken);
        if (batch.Count > 0)
        {
            await SyncBatchAsync(batch, cancellationToken);
        }

        // The other games only have something to take back when they were Rocket League before.
        var ids = batch.Select(entry => entry.Id).ToList();
        var unlinked = await context.EarnedAchievements
            .Where(earned => ids.Contains(earned.LibraryEntryId) && earned.GameAchievement!.Metric.StartsWith(RocketLeagueLadder.Prefix)
                && earned.LibraryEntry!.CatalogGameId != RocketLeagueLadder.CatalogGameId)
            .Select(earned => earned.LibraryEntryId).Distinct().ToListAsync(cancellationToken);
        foreach (var entry in batch)
        {
            var isRocketLeague = entry.Game?.Id == RocketLeagueLadder.CatalogGameId;
            if (isRocketLeague || unlinked.Contains(entry.Id))
            {
                await rocketLeague.SyncAsync(entry.Id, isRocketLeague, cancellationToken);
            }
        }
    }

    private async Task SyncBatchAsync(List<EntryHours> entries, CancellationToken cancellationToken)
    {
        var ids = entries.Select(entry => entry.Id).ToArray();
        var hours = entries.Select(entry => entry.Hours).ToArray();
        var keys = entries.Select(entry => KeyOf(entry.Game?.Id, entry.Title)).ToArray();
        await CreateGoalsAsync(entries.Zip(keys), cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"""
            DELETE FROM "EarnedAchievements" earned
            USING "GameAchievements" goal, unnest({ids}, {keys}, {hours}) AS played(entry, key, hours)
            WHERE goal."Id" = earned."GameAchievementId" AND goal."Metric" = {HourLadder.Metric}
                AND earned."LibraryEntryId" = played.entry AND (goal."GameKey" <> played.key OR goal."Target" > played.hours)
            """,
            cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "EarnedAchievements" ("LibraryEntryId", "GameAchievementId", "EarnedAt")
            SELECT entry."Id", goal."Id", {clock.GetUtcNow().UtcDateTime}
            FROM unnest({ids}, {keys}, {hours}) AS played(entry, key, hours)
            JOIN "LibraryEntries" entry ON entry."Id" = played.entry
            JOIN "GameAchievements" goal ON goal."GameKey" = played.key AND goal."Metric" = {HourLadder.Metric} AND goal."Target" <= played.hours
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
    }

    /// <summary>Goals are only added, never removed, as in every other set of achievements.</summary>
    private async Task CreateGoalsAsync(IEnumerable<(EntryHours Entry, string Key)> entries, CancellationToken cancellationToken)
    {
        // A catalogue game waits for its length, because goals that are too high would stay forever.
        var wanted = entries
            .Where(item => item.Entry.Game is null || item.Entry.Game.LengthReadAt is not null)
            .DistinctBy(item => item.Key)
            .OrderBy(item => item.Key, StringComparer.Ordinal)
            .SelectMany(item => HourLadder.For(item.Key, item.Entry.Game))
            .ToList();
        var keys = wanted.Select(goal => goal.GameKey).Distinct().ToList();
        var known = (await context.GameAchievements
                .Where(goal => goal.Metric == HourLadder.Metric && keys.Contains(goal.GameKey))
                .Select(goal => new { goal.GameKey, goal.Tier })
                .ToListAsync(cancellationToken))
            .Select(goal => (goal.GameKey, goal.Tier)).ToHashSet();
        foreach (var goal in wanted.Where(goal => !known.Contains((goal.GameKey, goal.Tier))))
        {
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO "GameAchievements" ("GameKey", "Metric", "Tier", "Target", "Difficulty")
                VALUES ({goal.GameKey}, {goal.Metric}, {goal.Tier}, {goal.Target}, {goal.Difficulty.ToString()}) ON CONFLICT DO NOTHING
                """,
                cancellationToken);
        }
    }

    private sealed record EntryHours(int Id, string Title, CatalogGame? Game, int Hours);
}

/// <summary>
/// Runs <see cref="HourAchievements.SyncAllAsync"/> when the application starts and then every hour. This heals what
/// no request or refresh could finish: a sync that failed after <see cref="CatalogRefresher"/> saved new lengths, a
/// length read during the request of another person, and games that were in a library before the achievements existed.
/// An idle run only reads, plus two statements that change nothing when everything is right.
/// </summary>
public sealed class HourAchievementsWorker(IServiceScopeFactory scopeFactory, ILogger<HourAchievementsWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromHours(1));
        do
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                await scope.ServiceProvider.GetRequiredService<HourAchievements>().SyncAllAsync(stoppingToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                // An unhandled error here would stop the whole API. The next hour tries again.
                logger.LogError(exception, "The hour achievements could not be updated.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
