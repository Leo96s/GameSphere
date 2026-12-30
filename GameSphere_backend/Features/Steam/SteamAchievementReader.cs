using GameSphere_backend.Data;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Shared;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Steam;

/// <summary>
/// Records the Steam achievements that each user has, for the games whose reading is due
/// (<see cref="LibraryEntry.SteamAchievementsDueAt"/>). It only adds: nothing is taken back when
/// Steam fails, hides the profile or changes its mind.
/// </summary>
public sealed class SteamAchievementReader(
    AppDbContext context, SteamClient client, SteamAchievementSets sets, TimeProvider clock, ILogger<SteamAchievementReader> logger)
{
    private const int MaxGamesPerRound = 100;
    private const int ParallelRequests = 4;

    /// <summary>How long a game waits after a failure.</summary>
    private static readonly TimeSpan RetryAfter = TimeSpan.FromHours(1);

    /// <summary>How old a set must be to be read again because of a name that it does not have.</summary>
    private static readonly TimeSpan UnknownNameAge = TimeSpan.FromHours(1);

    /// <summary>How long a manual refresh leaves alone a game that was read or tried.</summary>
    private static readonly TimeSpan AskAgainAfter = TimeSpan.FromMinutes(10);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>
    /// True when the game was read or tried less than 10 minutes ago. The next reading tells when that was:
    /// 7 days after a success, 1 hour after a claim or a failure.
    /// Accepted limit: a game whose weekly reading comes in 50 to 60 minutes also counts as recent, and is read
    /// within the hour.
    /// </summary>
    internal static bool IsRecent(DateTime? dueAt, DateTime now) =>
        dueAt > now + SteamAchievementSets.MaxAge - AskAgainAfter
        || (dueAt > now + RetryAfter - AskAgainAfter && dueAt <= now + RetryAfter);

    /// <summary>
    /// When to read a game that was just played: now, or 10 minutes after it was last read or tried. A reading that is
    /// already waiting is not put off, because the PC app reports a long session every few minutes.
    /// </summary>
    internal static DateTime AfterPlaying(DateTime? dueAt, DateTime now)
    {
        if (dueAt is not { } due || (due > now + AskAgainAfter && !IsRecent(due, now)))
        {
            return now;
        }

        var next = due <= now + AskAgainAfter ? due
            : due - (due > now + RetryAfter ? SteamAchievementSets.MaxAge : RetryAfter) + AskAgainAfter;
        return next > now ? next : now;
    }

    /// <summary>One round over the games of every user. One user failing does not stop the others.</summary>
    /// <returns>True when the round was full and no user failed, so the next one can start at once.</returns>
    public async Task<bool> ReadDueAsync(CancellationToken cancellationToken)
    {
        var due = await Due().Take(MaxGamesPerRound).ToListAsync(cancellationToken);
        var more = due.Count == MaxGamesPerRound;
        foreach (var user in due.GroupBy(game => game.UserId))
        {
            try
            {
                await ReadAsync(user.Key, user.ToList(), cancellationToken);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                more = false;
                // Only the internal id is logged. These games are tried again later.
                logger.LogError(exception, "The Steam achievements of user {UserId} could not be read.", user.Key);
            }

            context.ChangeTracker.Clear();
        }

        return more;
    }

    public async Task ReadUserAsync(int userId, CancellationToken cancellationToken) =>
        await ReadAsync(userId, await Due(userId).Take(MaxGamesPerRound).ToListAsync(cancellationToken), cancellationToken);

    /// <summary>The games to read, of active users with a linked account. The oldest first.</summary>
    private IQueryable<DueGame> Due(int? userId = null)
    {
        var now = Now;
        return context.LibraryEntries.AsNoTracking()
            .Where(entry => userId == null || entry.UserId == userId)
            .Where(entry => entry.SteamAppId != null && entry.SteamAchievementsDueAt <= now)
            .Where(entry => context.SteamAccounts.Any(account => account.UserId == entry.UserId)
                && context.Users.Any(user => user.Id == entry.UserId && user.isActive))
            .OrderBy(entry => entry.SteamAchievementsDueAt).ThenBy(entry => entry.Id)
            .Select(entry => new DueGame(entry.Id, entry.UserId, entry.SteamAppId!.Value));
    }

    private async Task ReadAsync(int userId, List<DueGame> due, CancellationToken cancellationToken)
    {
        if (due.Count == 0
            || await context.SteamAccounts.AsNoTracking().SingleOrDefaultAsync(account => account.UserId == userId, cancellationToken) is not { } account)
        {
            return;
        }

        // A game that is twice in the library is read once.
        var failed = 0;
        foreach (var chunk in due.GroupBy(game => game.AppId).Chunk(ParallelRequests))
        {
            if (await ClaimAsync(userId, account.SteamId, chunk.SelectMany(game => game).ToList(), cancellationToken) is not { } claim)
            {
                break;
            }

            var ask = new List<IGrouping<int, DueGame>>();
            var read = new List<(IGrouping<int, DueGame> Game, IReadOnlyList<SteamUnlock> Unlocked)>();
            var stale = new HashSet<int>();
            // Every set before the first request about the person, so that a failure here leaves none without anybody waiting.
            foreach (var game in claim.Games)
            {
                var set = await sets.EnsureAsync(game.Key, SteamAchievementSets.MaxAge, cancellationToken);
                if (set == SteamSetState.Unavailable)
                {
                    failed++;
                    continue;
                }

                if (set == SteamSetState.Stale)
                {
                    stale.Add(game.Key);
                }

                if (await context.SteamAchievements.AnyAsync(achievement => achievement.AppId == game.Key, cancellationToken))
                {
                    ask.Add(game);
                }
                else
                {
                    // Nothing can be earned in it, so Steam is not asked about this person.
                    read.Add((game, []));
                }
            }

            var answers = await Task.WhenAll(ask.Select(game => TryGetUnlockedAsync(account.SteamId, game.Key, cancellationToken)));
            foreach (var (game, unlocked) in ask.Zip(answers))
            {
                if (unlocked is null)
                {
                    failed++;
                    continue;
                }

                if (!stale.Contains(game.Key) && await ReadUnknownAsync(game.Key, unlocked, cancellationToken) != SteamSetState.UpToDate)
                {
                    stale.Add(game.Key);
                }

                read.Add((game, unlocked));
            }

            await StoreAsync(userId, account.SteamId, claim.Until, read, stale, cancellationToken);
        }

        if (failed > 0)
        {
            logger.LogWarning("The Steam achievements of {Count} games of user {UserId} could not be read.", failed, userId);
        }
    }

    /// <summary>
    /// Takes the games that are still due, just before they are read. Null when the linked account is another one.
    /// </summary>
    private async Task<(DateTime Until, List<IGrouping<int, DueGame>> Games)?> ClaimAsync(
        int userId, string steamId, List<DueGame> games, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        if (!await context.SteamAccounts.AnyAsync(account => account.UserId == userId && account.SteamId == steamId, cancellationToken))
        {
            return null;
        }

        var now = Now;
        var ids = games.Select(game => game.EntryId).ToList();
        var due = await context.LibraryEntries
            .Where(entry => entry.UserId == userId && ids.Contains(entry.Id) && entry.SteamAppId != null && entry.SteamAchievementsDueAt <= now)
            .Select(entry => new DueGame(entry.Id, entry.UserId, entry.SteamAppId!.Value))
            .ToListAsync(cancellationToken);
        // Another game can have been chosen for an entry, and another reading can have taken it.
        var claimed = games.Where(due.Contains).ToList();
        // Before asking, so that a game that always fails neither blocks the queue nor loops.
        // Without the ticks that the database does not keep, so that it can be compared later.
        var until = now + RetryAfter;
        until = until.AddTicks(-(until.Ticks % TimeSpan.TicksPerMicrosecond));
        var claimedIds = claimed.Select(game => game.EntryId).ToList();
        await context.LibraryEntries.Where(entry => claimedIds.Contains(entry.Id))
            .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.SteamAchievementsDueAt, until), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return (until, claimed.GroupBy(game => game.AppId).ToList());
    }

    /// <summary>Null when this game failed or the profile is private. Only the client runs in parallel.</summary>
    private async Task<IReadOnlyList<SteamUnlock>?> TryGetUnlockedAsync(string steamId, int appId, CancellationToken cancellationToken)
    {
        try
        {
            return await client.GetUnlockedAsync(steamId, appId, cancellationToken);
        }
        catch (SteamUnavailableException)
        {
            // Not logged here, because the caller counts the games that failed.
            return null;
        }
    }

    /// <summary>Steam can add achievements between two weekly readings of the set.</summary>
    private async Task<SteamSetState> ReadUnknownAsync(int appId, IReadOnlyList<SteamUnlock> unlocked, CancellationToken cancellationToken)
    {
        var names = unlocked.Select(achievement => achievement.ApiName).ToList();
        var known = await context.SteamAchievements
            .CountAsync(achievement => achievement.AppId == appId && names.Contains(achievement.ApiName), cancellationToken);
        return known < names.Count ? await sets.EnsureAsync(appId, UnknownNameAge, cancellationToken) : SteamSetState.UpToDate;
    }

    private async Task StoreAsync(
        int userId, string steamId, DateTime claimed, List<(IGrouping<int, DueGame> Game, IReadOnlyList<SteamUnlock> Unlocked)> read,
        HashSet<int> stale, CancellationToken cancellationToken)
    {
        if (read.Count == 0)
        {
            return;
        }

        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        if (!await context.SteamAccounts.AnyAsync(account => account.UserId == userId && account.SteamId == steamId, cancellationToken))
        {
            // Unlinked or linked to another account while Steam was answering.
            return;
        }

        var now = Now;
        foreach (var (game, unlocked) in read)
        {
            var appId = game.Key;
            var ids = game.Select(entry => entry.EntryId).ToList();
            // Another game can have been chosen for an entry in the meantime.
            var same = context.LibraryEntries.Where(entry => entry.UserId == userId && ids.Contains(entry.Id) && entry.SteamAppId == appId);
            var entries = await same.Select(entry => entry.Id).ToArrayAsync(cancellationToken);
            var names = unlocked.Select(achievement => achievement.ApiName).ToArray();
            var times = unlocked.Select(achievement => EarnedAt(achievement.UnlockTime, now)).ToArray();
            await context.Database.ExecuteSqlAsync(
                $"""
                INSERT INTO "EarnedAchievements" ("LibraryEntryId", "GameAchievementId", "EarnedAt")
                SELECT played.entry, achievement."GameAchievementId", done.at
                FROM unnest({entries}) AS played(entry)
                CROSS JOIN unnest({names}, {times}) AS done(name, at)
                JOIN "SteamAchievements" achievement ON achievement."AppId" = {appId} AND achievement."ApiName" = done.name
                ON CONFLICT ("LibraryEntryId", "GameAchievementId") DO UPDATE SET "EarnedAt" = EXCLUDED."EarnedAt", "FromApp" = FALSE
                    WHERE "EarnedAchievements"."FromApp"
                """,
                cancellationToken);
            // A game with an old set is read again soon.
            var next = now + (stale.Contains(appId) ? RetryAfter : SteamAchievementSets.MaxAge);
            // Unless it was asked for again in the meantime.
            await same.Where(entry => entry.SteamAchievementsDueAt == claimed).ExecuteUpdateAsync(
                set => set.SetProperty(entry => entry.SteamAchievementsDueAt, next), cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>Steam gives 0 for old unlocks without a date.</summary>
    private static DateTime EarnedAt(long unlockTime, DateTime now) =>
        unlockTime > 0 && unlockTime <= new DateTimeOffset(now).ToUnixTimeSeconds()
            ? DateTimeOffset.FromUnixTimeSeconds(unlockTime).UtcDateTime
            : now;

    private sealed record DueGame(int EntryId, int UserId, int AppId);
}
