using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.RocketLeague;

/// <summary>Records the matches and the typed totals of the Rocket League of a person.</summary>
public sealed class RocketLeagueService(
    AppDbContext context, LibraryService library, RocketLeagueAchievements achievements, TimeProvider clock)
{
    private static readonly TimeSpan OldestMatch = TimeSpan.FromDays(90);
    // The clock of a PC is not exact.
    private static readonly TimeSpan ClockMargin = TimeSpan.FromMinutes(5);

    public async Task<ServiceResponse<RocketLeagueMatchDto>> ReportAsync(
        int userId, int gameId, Guid key, RocketLeagueMatchRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        var (entry, failure) = await FindAsync<RocketLeagueMatchDto>(userId, gameId, cancellationToken);
        if (entry is null)
        {
            return failure!;
        }

        var stored = await context.RocketLeagueMatches
            .SingleOrDefaultAsync(found => found.LibraryEntryId == gameId && found.Key == key, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        var endedAt = request.EndedAt!.Value.UtcDateTime;
        // Only one that was left can change, when the person went back to it.
        if (stored is not null && (!stored.Left || (request.Left && endedAt <= stored.EndedAt)))
        {
            return FeatureResponse.Ok(new RocketLeagueMatchDto([]));
        }

        if (endedAt > now + ClockMargin || endedAt < now - OldestMatch)
        {
            return FeatureResponse.Fail<RocketLeagueMatchDto>("BadRequest", "match_invalid");
        }

        var match = ToMatch(gameId, key, endedAt, request);
        if (stored is null)
        {
            context.RocketLeagueMatches.Add(match);
        }
        else
        {
            match.Id = stored.Id;
            context.Entry(stored).CurrentValues.SetValues(match);
        }

        entry.UpdatedAt = now;
        var unlocked = await SaveAsync(gameId, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return FeatureResponse.Ok(new RocketLeagueMatchDto(unlocked));
    }

    public async Task<ServiceResponse<RocketLeagueCareerDto>> WriteCareerAsync(
        int userId, int gameId, RocketLeagueCareerRequest request, CancellationToken cancellationToken)
    {
        await using var transaction = await context.LockUserAsync(userId, cancellationToken);
        var (entry, failure) = await FindAsync<RocketLeagueCareerDto>(userId, gameId, cancellationToken);
        if (entry is null)
        {
            return failure!;
        }

        var career = await context.RocketLeagueCareers.SingleOrDefaultAsync(found => found.LibraryEntryId == gameId, cancellationToken);
        var now = clock.GetUtcNow().UtcDateTime;
        // A number that did not change keeps its date, and the matches after it.
        DateTime? At(int? written, int? before, DateTime? at) => written is null ? null : written == before ? at : now;
        var next = new RocketLeagueCareer
        {
            LibraryEntryId = gameId,
            Wins = request.Wins, WinsAt = At(request.Wins, career?.Wins, career?.WinsAt),
            Goals = request.Goals, GoalsAt = At(request.Goals, career?.Goals, career?.GoalsAt),
            Mvps = request.Mvps, MvpsAt = At(request.Mvps, career?.Mvps, career?.MvpsAt),
            Saves = request.Saves, SavesAt = At(request.Saves, career?.Saves, career?.SavesAt),
            Shots = request.Shots, ShotsAt = At(request.Shots, career?.Shots, career?.ShotsAt),
            Assists = request.Assists, AssistsAt = At(request.Assists, career?.Assists, career?.AssistsAt),
        };
        var isEmpty = new[] { request.Wins, request.Goals, request.Mvps, request.Saves, request.Shots, request.Assists }.All(value => value is null);
        if (career is null)
        {
            if (!isEmpty)
            {
                context.RocketLeagueCareers.Add(next);
            }
        }
        else if (isEmpty)
        {
            context.RocketLeagueCareers.Remove(career);
        }
        else
        {
            context.Entry(career).CurrentValues.SetValues(next);
        }

        entry.UpdatedAt = now;
        var unlocked = await SaveAsync(gameId, cancellationToken);
        var view = (await achievements.ReadAsync(gameId, cancellationToken)).View;
        await transaction.CommitAsync(cancellationToken);
        return FeatureResponse.Ok(new RocketLeagueCareerDto(view, unlocked));
    }

    /// <summary>Another user's game looks missing.</summary>
    private async Task<(LibraryEntry? Entry, ServiceResponse<T>? Failure)> FindAsync<T>(
        int userId, int gameId, CancellationToken cancellationToken)
    {
        var entry = await library.FindOwnedAsync(userId, gameId, cancellationToken);
        return entry switch
        {
            null => (null, FeatureResponse.Fail<T>("NotFound", "game_not_found")),
            { CatalogGameId: not RocketLeagueLadder.CatalogGameId } => (null, FeatureResponse.Fail<T>("BadRequest", "not_rocket_league")),
            _ => (entry, null),
        };
    }

    /// <returns>The achievements that are done now and were not before.</returns>
    private async Task<List<AchievementDto>> SaveAsync(int gameId, CancellationToken cancellationToken)
    {
        var earned = context.EarnedAchievements.AsNoTracking().Where(candidate => candidate.LibraryEntryId == gameId
            && candidate.GameAchievement!.Metric.StartsWith(RocketLeagueLadder.Prefix));
        var before = await earned.Select(candidate => candidate.GameAchievementId).ToListAsync(cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
        await achievements.SyncAsync(gameId, isRocketLeague: true, cancellationToken);
        var unlocked = await earned.Where(candidate => !before.Contains(candidate.GameAchievementId))
                .OrderBy(candidate => candidate.GameAchievement!.Metric).ThenBy(candidate => candidate.GameAchievement!.Tier)
                .Select(candidate => new { candidate.GameAchievement, candidate.EarnedAt })
                .ToListAsync(cancellationToken);
        var position = await AchievementPositions.ReadAsync(
            context, unlocked.Select(item => (gameId, item.GameAchievement!)), cancellationToken);
        return unlocked.Select(item => AchievementDto.From(
            item.GameAchievement!, item.GameAchievement!.Target, item.EarnedAt, position(gameId, item.GameAchievement))).ToList();
    }

    /// <summary>A feat that the numbers of the match do not allow is dropped, and the match stays.</summary>
    private static RocketLeagueMatch ToMatch(int gameId, Guid key, DateTime endedAt, RocketLeagueMatchRequest request)
    {
        int Feat(string name, int most) => Math.Clamp(request.Feats?.GetValueOrDefault(name) ?? 0, 0, int.MaxValue) is var count
            && count <= most ? count : 0;

        var won = request.Won!.Value && !request.Left;
        return new RocketLeagueMatch
        {
            LibraryEntryId = gameId, Key = key, EndedAt = endedAt, Won = won, Overtime = request.Overtime, Left = request.Left,
            Goals = request.Goals, Shots = request.Shots, Assists = request.Assists, Saves = request.Saves,
            Demos = request.Demos, Touches = request.Touches, Score = request.Score, Playlist = request.Playlist,
            // Only one player of the winning team is the best of the match.
            Mvp = Feat("MVP", won ? 1 : 0),
            HatTrick = Feat("HatTrick", request.Goals >= 3 ? 1 : 0),
            EpicSave = Feat("EpicSave", request.Saves),
            Savior = Feat("Savior", request.Saves),
            AerialGoal = Feat("AerialGoal", request.Goals),
            BicycleHit = Feat("BicycleHit", 200),
            OvertimeGoal = Feat("OvertimeGoal", request.Overtime && request.Goals > 0 ? 1 : 0),
        };
    }
}
