using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.PlaySessions;

/// <summary>
/// Adds the time played in a PC to the hours of a game. The same time never counts twice, not even when
/// Steam or typed hours may already have it: in case of doubt, less is counted.
/// </summary>
public sealed class PlaySessionService(
    AppDbContext context, LibraryService library, HourAchievements hourAchievements, SteamAchievementsSignal achievements,
    TimeProvider clock)
{
    private static readonly TimeSpan OldestStart = TimeSpan.FromDays(90);
    // The clock of a PC is not exact.
    private static readonly TimeSpan ClockMargin = TimeSpan.FromMinutes(5);

    public async Task<ServiceResponse<PlaySessionDto>> ReportAsync(
        int userId, int gameId, Guid key, DateTime startedAt, int minutes, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        if (await library.FindOwnedAsync(userId, gameId, cancellationToken) is not { } entry)
        {
            return FeatureResponse.Fail<PlaySessionDto>("NotFound", "game_not_found");
        }

        var session = await context.PlaySessions
            .SingleOrDefaultAsync(found => found.LibraryEntryId == gameId && found.Key == key, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        var start = session?.StartedAt ?? startedAt;
        if (start > now + ClockMargin || start < now - OldestStart || minutes < 0 || minutes > (now - start + ClockMargin).TotalMinutes)
        {
            return FeatureResponse.Fail<PlaySessionDto>("BadRequest", "session_invalid");
        }

        if (session is not null && minutes <= session.Minutes)
        {
            return FeatureResponse.Ok(new PlaySessionDto(LibraryEntryDto.From(entry).PlayTime, []));
        }

        var before = await EarnedHours(gameId).Select(earned => earned.GameAchievementId).ToListAsync(cancellationToken);
        var chosen = entry.SelectedPlayTimeSource;
        // Played before the hours were typed or chosen, but only now known: the choice stays.
        var isBeforeChange = session is null && entry.HoursChangedAt is { } changedAt && start < changedAt
            && AppHours.Total(0, changedAt, [new PlaySession { StartedAt = start, Minutes = minutes }]) == 0;
        var app = entry.PlayTimes.FirstOrDefault(record => record.Source == PlayTimeSource.Pc) ?? StartAppTime(entry, now);
        var isNewTime = minutes > (session?.Minutes ?? 0);
        // The hours that the person typed stay chosen until the app sees new time.
        if (chosen is not null && isBeforeChange)
        {
            entry.SelectedPlayTimeSource = chosen;
        }
        else if (chosen is PlayTimeSource.Manual or PlayTimeSource.File && isNewTime)
        {
            entry.SelectedPlayTimeSource = PlayTimeSource.Pc;
        }

        var sessions = await context.PlaySessions.Where(found => found.LibraryEntryId == gameId).ToListAsync(cancellationToken);
        if (session is null)
        {
            session = new PlaySession { LibraryEntryId = gameId, Key = key, StartedAt = start };
            context.PlaySessions.Add(session);
            sessions.Add(session);
        }

        session.Minutes = minutes;
        var total = AppHours.Total(app.AnchorMinutes, app.AnchorAt, sessions);
        if (total != app.Minutes)
        {
            entry.SetPlayTime(PlayTimeSource.Pc, total, now);
        }

        // The game was played, so Steam may have new achievements of it.
        var readsAchievements = isNewTime && entry.SteamAppId is not null
            && await context.SteamAccounts.AnyAsync(account => account.UserId == userId, cancellationToken);
        if (readsAchievements)
        {
            entry.SteamAchievementsDueAt = SteamAchievementReader.AfterPlaying(entry.SteamAchievementsDueAt, now);
        }

        entry.UpdatedAt = now;
        await context.SaveChangesAsync(cancellationToken);
        await hourAchievements.SyncAsync(entry.Id, cancellationToken);
        var unlocked = await EarnedHours(gameId).AsNoTracking()
            .Where(earned => !before.Contains(earned.GameAchievementId))
            .OrderBy(earned => earned.GameAchievement!.Tier)
            .Select(earned => new { earned.GameAchievement, earned.EarnedAt })
            .ToListAsync(cancellationToken);
        var position = await AchievementPositions.ReadAsync(
            context, unlocked.Select(earned => (gameId, earned.GameAchievement!)), cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        if (readsAchievements)
        {
            achievements.Raise();
        }

        return FeatureResponse.Ok(new PlaySessionDto(
            LibraryEntryDto.From(entry).PlayTime,
            unlocked.Select(earned => AchievementDto.From(
                earned.GameAchievement!, earned.GameAchievement!.Target, earned.EarnedAt, position(gameId, earned.GameAchievement))).ToList()));
    }

    /// <summary>The hours of the app start from those that count, which it replaces as the source.</summary>
    private static PlayTimeRecord StartAppTime(LibraryEntry entry, DateTime now)
    {
        var selected = entry.PlayTimes.FirstOrDefault(record => record.Source == entry.SelectedPlayTimeSource);
        var anchorAt = selected?.RecordedAt;
        // Hours that were chosen already had what was played until the choice.
        if (selected?.Source is PlayTimeSource.Manual or PlayTimeSource.File && entry.HoursChangedAt > anchorAt)
        {
            anchorAt = entry.HoursChangedAt;
        }

        var app = entry.AnchorAppTime(selected?.Minutes ?? 0, anchorAt, now);
        app.FollowsSteam = selected is null ? entry.SteamAppId is not null : selected.Source == PlayTimeSource.Steam;
        app.FollowsEpic = selected?.Source == PlayTimeSource.Epic;
        entry.SelectedPlayTimeSource = PlayTimeSource.Pc;
        return app;
    }

    private IQueryable<EarnedAchievement> EarnedHours(int gameId) =>
        context.EarnedAchievements.Where(earned => earned.LibraryEntryId == gameId && earned.GameAchievement!.Metric == HourLadder.Metric);
}
