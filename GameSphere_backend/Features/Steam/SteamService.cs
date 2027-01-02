using System.Linq.Expressions;
using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.PlaySessions;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Steam;

/// <summary>Links a Steam account and brings the hours of the games that are in the library.</summary>
public sealed class SteamService(
    AppDbContext context, SteamClient client, SteamLogin login, LibraryService library, HourAchievements hourAchievements, IOptions<SteamOptions> options,
    SteamAchievementsSignal achievements, TimeProvider clock, GameKeys gameKeys, ILogger<SteamService> logger)
{
    /// <summary>How long the hours stay before they are read again on their own.</summary>
    private static readonly TimeSpan MaxAge = TimeSpan.FromHours(12);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<SteamStatusDto> GetStatusAsync(int userId, CancellationToken cancellationToken)
    {
        var account = await context.SteamAccounts.AsNoTracking().SingleOrDefaultAsync(Of(userId), cancellationToken);
        var now = Now;
        var pending = account is null ? 0 : await context.LibraryEntries.CountAsync(
            entry => entry.UserId == userId && entry.SteamAppId != null && entry.SteamAchievementsDueAt <= now, cancellationToken);
        return new SteamStatusDto(options.Value.IsEnabled, account is not null, account?.SyncedAt, pending);
    }

    public ServiceResponse<SteamLinkDto> StartLink(int userId) => options.Value.IsEnabled
        ? FeatureResponse.Ok(new SteamLinkDto(login.CreateAddress(userId)))
        : FeatureResponse.Fail<SteamLinkDto>("Unavailable", "steam_unavailable");

    public Task<ServiceResponse<bool>> ConfirmLinkAsync(int userId, IReadOnlyDictionary<string, string> answer, CancellationToken cancellationToken) =>
        TryAsync(async () =>
        {
            if (await login.ReadAnswerAsync(userId, answer, cancellationToken) is not { } steamId)
            {
                return FeatureResponse.Fail<bool>("BadRequest", "steam_link_invalid");
            }

            // Another account can have other games, so nothing of the previous one stays.
            await using var transaction = await context.LockUserAsync(userId, cancellationToken);
            await RemoveAsync(userId, cancellationToken);
            context.SteamAccounts.Add(new SteamAccount { UserId = userId, SteamId = steamId, LinkedAt = Now });
            await context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return FeatureResponse.Ok(true);
        });

    public async Task UnlinkAsync(int userId, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        await RemoveAsync(userId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public Task<ServiceResponse<IReadOnlyList<SteamGameDto>>> ListGamesAsync(int userId, CancellationToken cancellationToken) =>
        WithGamesAsync(userId, async (_, games) =>
        {
            var entries = await context.LibraryEntries.Where(entry => entry.UserId == userId)
                .Select(entry => new { entry.SteamAppId, entry.Title }).ToListAsync(cancellationToken);
            var ids = entries.Select(entry => entry.SteamAppId).ToHashSet();
            var titles = entries.Select(entry => Simplify(entry.Title)).ToHashSet();
            return FeatureResponse.Ok<IReadOnlyList<SteamGameDto>>(games
                .OrderBy(game => game.Name, StringComparer.OrdinalIgnoreCase)
                .Select(game => new SteamGameDto(game.AppId, game.Name, game.Minutes, ids.Contains(game.AppId) || titles.Contains(Simplify(game.Name))))
                .ToList());
        }, cancellationToken);

    /// <summary>Uses the hours of a Steam game for a game of the library, whatever their titles are.</summary>
    public async Task<ServiceResponse<LibraryEntryDto>> ChooseGameAsync(int userId, int gameId, int appId, CancellationToken cancellationToken)
    {
        if (await library.FindOwnedAsync(userId, gameId, cancellationToken) is null)
        {
            return LibraryService.NotFound();
        }

        return await WithGamesAsync(userId, async (steamId, games) =>
        {
            if (games.FirstOrDefault(game => game.AppId == appId) is not { } chosen)
            {
                return FeatureResponse.Fail<LibraryEntryDto>("BadRequest", "steam_game_not_found");
            }

            await using var transaction = await context.LockUserAsync(userId, cancellationToken);
            if (!await IsLinkedToAsync(userId, steamId, cancellationToken))
            {
                return FeatureResponse.Fail<LibraryEntryDto>("Conflict", "steam_not_linked");
            }

            // Read again, because it can have changed while Steam was answering.
            context.ChangeTracker.Clear();
            if (await library.FindOwnedAsync(userId, gameId, cancellationToken) is not { } entry)
            {
                return LibraryService.NotFound();
            }

            // The proof was of the game that was there before.
            entry.HasSteamRecord &= entry.SteamAppId == appId;
            entry.SteamAppId = appId;
            entry.IsInSteamAccount = true;
            entry.SteamAchievementsDueAt = Now;
            entry.SetSteamTime(chosen.Minutes, Now);
            entry.SelectedPlayTimeSource = PlayTimeSource.Steam;
            // The person chose these hours, so older ones that arrive later do not replace them.
            entry.HoursChangedAt = Now;
            await context.SaveChangesAsync(cancellationToken);
            // The achievements of the game that was there before leave with it.
            var key = SteamAchievementSets.KeyOf(appId);
            await context.EarnedAchievements
                .Where(earned => earned.LibraryEntryId == gameId
                    && earned.GameAchievement!.Metric == SteamAchievementSets.Metric && earned.GameAchievement.GameKey != key)
                .ExecuteDeleteAsync(cancellationToken);
            await hourAchievements.SyncAsync(entry.Id, cancellationToken);
            await SteamRepeats.RefreshEntriesAsync(context, gameKeys, [entry], cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            achievements.Raise();
            return FeatureResponse.Ok(LibraryEntryDto.From(entry));
        }, cancellationToken);
    }

    /// <summary>The person asked, so the achievements are read again, except of games read or tried a moment ago.</summary>
    public Task<ServiceResponse<SteamSyncDto>> SyncAsync(int userId, CancellationToken cancellationToken) =>
        SyncAsync(userId, asked: true, cancellationToken);

    /// <param name="asked">False for a reading that no person asked for, as that of a PC or of the worker.</param>
    public Task<ServiceResponse<SteamSyncDto>> SyncAsync(int userId, bool asked, CancellationToken cancellationToken) =>
        WithGamesAsync(userId, async (steamId, games) =>
        {
            await using var transaction = await context.LockUserAsync(userId, cancellationToken);
            if (await context.SteamAccounts.SingleOrDefaultAsync(Of(userId), cancellationToken) is not { } account
                || account.SteamId != steamId)
            {
                // Unlinked or linked to another account while Steam was answering.
                return FeatureResponse.Fail<SteamSyncDto>("Conflict", "steam_not_linked");
            }

            var entries = await context.LibraryEntries.Include(entry => entry.PlayTimes)
                .Where(entry => entry.UserId == userId).ToListAsync(cancellationToken);
            var byId = games.ToDictionary(game => game.AppId);
            // Two Steam games can have the same name, such as a game and its new edition.
            var byTitle = games.GroupBy(game => Simplify(game.Name))
                .ToDictionary(group => group.Key, group => group.MaxBy(game => game.Minutes)!);
            var updated = 0;
            var marked = false;
            void Mark(LibraryEntry entry)
            {
                entry.SteamAchievementsDueAt = Now;
                marked = true;
            }

            foreach (var entry in entries)
            {
                var game = entry.SteamAppId is { } appId ? byId.GetValueOrDefault(appId) : byTitle.GetValueOrDefault(Simplify(entry.Title));
                // An empty list says nothing about what the account has.
                if (games.Count > 0 && (game is not null || entry.SteamAppId is not null))
                {
                    entry.IsInSteamAccount = game is not null;
                }

                if (game is null)
                {
                    if (asked && entry.SteamAppId is not null && !SteamAchievementReader.IsRecent(entry.SteamAchievementsDueAt, Now))
                    {
                        Mark(entry);
                    }

                    continue;
                }

                // Automatically, only a game that is new here or was played can have new achievements.
                if (entry.SteamAppId is null
                    || entry.PlayTimes.FirstOrDefault(record => record.Source == PlayTimeSource.Steam)?.Minutes != game.Minutes
                    || (asked && !SteamAchievementReader.IsRecent(entry.SteamAchievementsDueAt, Now)))
                {
                    Mark(entry);
                }

                entry.SteamAppId = game.AppId;
                entry.SetSteamTime(game.Minutes, Now);
                // A source that the user already has keeps counting until the user chooses another.
                entry.SelectedPlayTimeSource ??= PlayTimeSource.Steam;
                updated++;
            }

            account.SyncedAt = Now;
            await context.SaveChangesAsync(cancellationToken);
            await hourAchievements.SyncUserAsync(userId, cancellationToken);
            var linked = await context.LibraryEntries.Where(entry => entry.UserId == userId && entry.SteamAppId != null)
                .ToListAsync(cancellationToken);
            await SteamRepeats.RefreshEntriesAsync(context, gameKeys, linked, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            if (marked)
            {
                achievements.Raise();
            }

            return FeatureResponse.Ok(new SteamSyncDto(updated));
        }, cancellationToken);

    /// <summary>Reads again the accounts with old hours, or with a game added after the last reading.</summary>
    public async Task SyncOldAsync(CancellationToken cancellationToken)
    {
        var oldest = Now - MaxAge;
        var users = await context.SteamAccounts
            .Where(account => context.Users.Any(user => user.Id == account.UserId && user.isActive))
            .Where(account => account.CheckedAt == null || account.CheckedAt < oldest
                || context.LibraryEntries.Any(entry => entry.UserId == account.UserId && entry.CreatedAt > account.CheckedAt))
            .OrderBy(account => account.CheckedAt)
            .Select(account => account.UserId)
            .ToListAsync(cancellationToken);
        foreach (var userId in users)
        {
            var response = await SyncAsync(userId, asked: false, cancellationToken);
            context.ChangeTracker.Clear();
            if (response.Message == "steam_unavailable")
            {
                // The others would probably fail too. The next round goes on with them.
                return;
            }
        }
    }

    /// <summary>To check under the lock of the user, after Steam answered about <paramref name="steamId"/>.</summary>
    internal Task<bool> IsLinkedToAsync(int userId, string steamId, CancellationToken cancellationToken) =>
        context.SteamAccounts.AnyAsync(account => account.UserId == userId && account.SteamId == steamId, cancellationToken);

    /// <summary>Gives <paramref name="use"/> the identifier that was asked about and its games.</summary>
    internal async Task<ServiceResponse<T>> WithGamesAsync<T>(
        int userId, Func<string, IReadOnlyList<SteamGame>, Task<ServiceResponse<T>>> use, CancellationToken cancellationToken)
    {
        if (await context.SteamAccounts.AsNoTracking().SingleOrDefaultAsync(Of(userId), cancellationToken) is not { } account)
        {
            return FeatureResponse.Fail<T>("Conflict", "steam_not_linked");
        }

        return await TryAsync(async () =>
        {
            // Before asking, so that an account that always fails goes to the end of the queue.
            await context.SteamAccounts.Where(Of(userId)).ExecuteUpdateAsync(set => set.SetProperty(item => item.CheckedAt, Now), cancellationToken);
            var games = await client.ListGamesAsync(account.SteamId, cancellationToken);
            return games is null ? FeatureResponse.Fail<T>("Conflict", "steam_private") : await use(account.SteamId, games);
        });
    }

    private async Task<ServiceResponse<T>> TryAsync<T>(Func<Task<ServiceResponse<T>>> action)
    {
        if (!options.Value.IsEnabled)
        {
            return FeatureResponse.Fail<T>("Unavailable", "steam_unavailable");
        }

        try
        {
            return await action();
        }
        catch (SteamUnavailableException exception)
        {
            logger.LogWarning(exception, "Steam is unavailable.");
            return FeatureResponse.Fail<T>("Unavailable", "steam_unavailable");
        }
    }

    private async Task RemoveAsync(int userId, CancellationToken cancellationToken)
    {
        // Without an account, the Steam numbers and hours came from a PC, and they stay.
        if (!await context.SteamAccounts.AnyAsync(Of(userId), cancellationToken))
        {
            return;
        }

        var entries = await context.LibraryEntries.Include(entry => entry.PlayTimes)
            .Where(entry => entry.UserId == userId && (entry.SteamAppId != null
                || entry.PlayTimes.Any(record => record.Source == PlayTimeSource.Steam || record.FollowsSteam)))
            .ToListAsync(cancellationToken);
        var ids = entries.Select(entry => entry.Id).ToList();
        var sessions = (await context.PlaySessions.Where(session => ids.Contains(session.LibraryEntryId)).ToListAsync(cancellationToken))
            .ToLookup(session => session.LibraryEntryId);
        foreach (var entry in entries)
        {
            // A number that a PC proved stays, so that what it gave stays to be seen.
            entry.SteamAppId = entry.HasSteamRecord ? entry.SteamAppId : null;
            entry.IsInSteamAccount = null;
            entry.SteamAchievementsDueAt = null;
            entry.PlayTimes.RemoveAll(record => record.Source == PlayTimeSource.Steam);
            var followed = entry.PlayTimes.FirstOrDefault(record => record.FollowsSteam);
            if (followed is not null)
            {
                entry.KeepOnlySessions(followed, sessions[entry.Id].ToList(), Now);
            }

            if (entry.PlayTimes.FirstOrDefault(record => record.Source == PlayTimeSource.Pc) is { } app && (app == followed || app.FollowsEpic))
            {
                entry.FollowRemainingStore(app, PlayTimeSource.Epic, app.FollowsEpic, Now);
            }

            entry.SelectLatestIfGone();
        }

        await context.SaveChangesAsync(cancellationToken);
        await context.EarnedAchievements
            .Where(earned => earned.LibraryEntry!.UserId == userId && earned.GameAchievement!.Metric == SteamAchievementSets.Metric
                && !earned.FromApp)
            .ExecuteDeleteAsync(cancellationToken);
        await hourAchievements.SyncUserAsync(userId, cancellationToken);
        await context.SteamAccounts.Where(Of(userId)).ExecuteDeleteAsync(cancellationToken);
    }

    private static Expression<Func<SteamAccount, bool>> Of(int userId) => account => account.UserId == userId;

    /// <summary>Steam names can have trademark signs, which nobody types in a title.</summary>
    internal static string Simplify(string title) => GameKeys.Simplify(string.Concat(title.Where(character => character is not ('™' or '®' or '©'))));
}
