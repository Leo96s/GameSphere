using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.Features.StoreHours;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Steam;

/// <summary>
/// Gives the official achievements that the record on a PC says were earned. The app says it, so it is worth what an
/// edited save is worth, and it only changes the profile of who sends it. Nothing goes to Steam and nothing is taken back.
/// </summary>
public sealed class SteamRecordService(
    AppDbContext context, StoreHoursService storeHours, SteamAchievementSets sets, IOptions<SteamOptions> options, TimeProvider clock, GameKeys gameKeys)
{
    public const string RateLimit = "steam-record";
    public const int RequestsPerMinute = 120;

    /// <summary>How old a set must be to be read again because of a name that it does not have.</summary>
    private static readonly TimeSpan UnknownNameAge = TimeSpan.FromHours(1);

    private static readonly DateTime Oldest = new(2003, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public async Task<ServiceResponse<SteamRecordDto>> SetAsync(
        int userId, int gameId, SteamRecordRequest request, CancellationToken cancellationToken)
    {
        var appId = request.SteamAppId!.Value;
        if (!options.Value.IsEnabled)
        {
            return FeatureResponse.Fail<SteamRecordDto>("Unavailable", "steam_unavailable");
        }

        // Before the lock, so that nothing of the person waits for the catalogue or for Steam.
        var confirmed = await storeHours.ConfirmAsync(userId, gameId, appId, cancellationToken);
        if (!confirmed.Success)
        {
            return FeatureResponse.Fail<SteamRecordDto>(confirmed.Type!, confirmed.Message!);
        }

        var sent = request.Achievements!.DistinctBy(achievement => achievement.Name, StringComparer.Ordinal).ToList();
        // A name with the null character is in no list, and the database does not take it.
        var names = sent.Select(achievement => achievement.Name!).Where(name => !name.Contains('\0')).ToList();
        if (await sets.EnsureAsync(appId, SteamAchievementSets.MaxAge, cancellationToken) == SteamSetState.Unavailable)
        {
            return FeatureResponse.Fail<SteamRecordDto>("Unavailable", "steam_unavailable");
        }

        if (await context.SteamAchievements.CountAsync(
            achievement => achievement.AppId == appId && names.Contains(achievement.ApiName), cancellationToken) < names.Count)
        {
            // Steam can have added achievements since the set was read.
            await sets.EnsureAsync(appId, UnknownNameAge, cancellationToken);
        }

        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        if (await context.LibraryEntries.SingleOrDefaultAsync(
            candidate => candidate.Id == gameId && candidate.UserId == userId, cancellationToken) is not { } entry)
        {
            return FeatureResponse.Fail<SteamRecordDto>("NotFound", "game_not_found");
        }

        // Looked at again under the lock. A number that is already there is never changed.
        if (entry.CatalogGameId != confirmed.Data || (entry.SteamAppId ?? appId) != appId)
        {
            return FeatureResponse.Fail<SteamRecordDto>("BadRequest", "steam_app_mismatch");
        }

        var now = clock.GetUtcNow().UtcDateTime;
        var official = await context.SteamAchievements.AsNoTracking().Include(achievement => achievement.GameAchievement)
            .Where(achievement => achievement.AppId == appId && names.Contains(achievement.ApiName))
            .OrderBy(achievement => achievement.GameAchievement!.Tier)
            .ToListAsync(cancellationToken);
        // The number only stays with an accepted achievement, so that a sending without one changes nothing that is shown.
        if (entry.SteamAppId is null && official.Count > 0)
        {
            entry.SteamAppId = appId;
            entry.IsInSteamAccount = null;
            if (await context.SteamAccounts.SingleOrDefaultAsync(account => account.UserId == userId, cancellationToken) is { } account)
            {
                // The next round reads the account again, which says if this game is in it.
                entry.SteamAchievementsDueAt = now;
                account.CheckedAt = null;
            }
        }

        var earned = await context.EarnedAchievements.Where(candidate => candidate.LibraryEntryId == gameId)
            .Select(candidate => candidate.GameAchievementId).ToHashSetAsync(cancellationToken);
        var times = sent.ToDictionary(achievement => achievement.Name!, achievement => achievement.UnlockedAt?.UtcDateTime, StringComparer.Ordinal);
        var added = new List<AchievementDto>();
        foreach (var achievement in official.Where(achievement => !earned.Contains(achievement.GameAchievementId)))
        {
            var at = times[achievement.ApiName] is { } time && time >= Oldest && time <= now ? time : now;
            context.EarnedAchievements.Add(new EarnedAchievement
            {
                LibraryEntryId = gameId, GameAchievementId = achievement.GameAchievementId, EarnedAt = at, FromApp = true,
            });
            added.Add(AchievementDto.From(
                achievement.GameAchievement!, 1, at, AchievementPosition.Alone, achievement, fromApp: true));
        }

        entry.HasSteamRecord |= official.Count > 0;
        await context.SaveChangesAsync(cancellationToken);
        await SteamRepeats.RefreshEntriesAsync(context, gameKeys, [entry], cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return FeatureResponse.Ok(new SteamRecordDto(added, sent.Count - official.Count));
    }
}
