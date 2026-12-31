using GameSphere_backend.Data;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.RocketLeague;

/// <summary>What the matches and the typed totals of one entry add up to.</summary>
public sealed record RocketLeagueNumbers(RocketLeagueDto View, IReadOnlyDictionary<string, long> Values);

/// <summary>
/// Keeps the Rocket League achievements equal to the matches and the typed totals. What the matches prove stays;
/// what only a typed total gives is taken back when it goes down. It runs with the hour achievements, inside the
/// lock of the user.
/// </summary>
public sealed class RocketLeagueAchievements(AppDbContext context, TimeProvider clock)
{
    public async Task<RocketLeagueNumbers> ReadAsync(int entryId, CancellationToken cancellationToken)
    {
        var matches = await context.RocketLeagueMatches.AsNoTracking()
            .Where(match => match.LibraryEntryId == entryId).ToListAsync(cancellationToken);
        var career = await context.RocketLeagueCareers.AsNoTracking()
            .SingleOrDefaultAsync(found => found.LibraryEntryId == entryId, cancellationToken);
        var values = new Dictionary<string, long>();

        // The value is what is shown; what proves an achievement is never lower than all the matches.
        RocketLeagueTotalDto Count(string metric, int? written, DateTime? at, Func<RocketLeagueMatch, int> of)
        {
            var all = matches.Sum(match => (long)of(match));
            var total = written is { } typed
                ? typed + matches.Where(match => match.EndedAt > at).Sum(match => (long)of(match))
                : all;
            values[RocketLeagueLadder.Prefix + metric] = Math.Max(all, total);
            return new RocketLeagueTotalDto(written, all, total, at);
        }

        void Best(string metric, Func<RocketLeagueMatch, int> of) =>
            values[RocketLeagueLadder.Prefix + metric] = matches.Select(of).DefaultIfEmpty().Max();

        var totals = new RocketLeagueTotalsDto(
            Count("wins", career?.Wins, career?.WinsAt, match => match.Won ? 1 : 0),
            Count("goals", career?.Goals, career?.GoalsAt, match => match.Goals),
            Count("mvps", career?.Mvps, career?.MvpsAt, match => match.Mvp),
            Count("saves", career?.Saves, career?.SavesAt, match => match.Saves),
            Count("shots", career?.Shots, career?.ShotsAt, match => match.Shots),
            Count("assists", career?.Assists, career?.AssistsAt, match => match.Assists),
            Count("demos", null, null, match => match.Demos),
            Count("overtimeWins", null, null, match => match.Won && match.Overtime ? 1 : 0),
            Count("hatTricks", null, null, match => match.HatTrick),
            Count("epicSaves", null, null, match => match.EpicSave));
        Count("aerialGoals", null, null, match => match.AerialGoal);
        Count("overtimeGoals", null, null, match => match.OvertimeGoal);
        Count("bicycleHits", null, null, match => match.BicycleHit);
        Best("matchGoals", match => match.Goals);
        Best("matchSaves", match => match.Saves);
        Best("matchAssists", match => match.Assists);
        Best("matchScore", match => match.Score);
        Best("matchDemos", match => match.Demos);

        var last = matches.OrderByDescending(match => match.EndedAt).ThenByDescending(match => match.Id).FirstOrDefault();
        return new RocketLeagueNumbers(
            new RocketLeagueDto(totals, matches.Count, matches.Count == 0 ? null : matches.Min(match => match.EndedAt), last is null ? null : new RocketLeagueLastMatchDto(
                last.EndedAt, last.Won, last.Overtime, last.Goals, last.Shots, last.Assists, last.Saves, last.Demos, last.Score,
                last.Mvp > 0, last.Left)),
            values);
    }

    /// <summary>The caller must hold the lock of the owner and own the transaction. Running it twice changes nothing.</summary>
    public async Task SyncAsync(int entryId, bool isRocketLeague, CancellationToken cancellationToken)
    {
        var earned = context.EarnedAchievements.Where(candidate => candidate.LibraryEntryId == entryId
            && candidate.GameAchievement!.Metric.StartsWith(RocketLeagueLadder.Prefix));
        if (!isRocketLeague)
        {
            // The matches stay, so linking the game again gives them back.
            await earned.ExecuteDeleteAsync(cancellationToken);
            return;
        }

        var goals = await GoalsAsync(cancellationToken);
        var values = (await ReadAsync(entryId, cancellationToken)).Values;
        var reached = goals.Where(goal => values.GetValueOrDefault(goal.Metric) >= goal.Target).Select(goal => goal.Id).ToArray();
        await earned.Where(candidate => !reached.Contains(candidate.GameAchievementId)).ExecuteDeleteAsync(cancellationToken);
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "EarnedAchievements" ("LibraryEntryId", "GameAchievementId", "EarnedAt")
            SELECT {entryId}, goal, {clock.GetUtcNow().UtcDateTime} FROM unnest({reached}) AS goal
            ON CONFLICT DO NOTHING
            """,
            cancellationToken);
    }

    private async Task<List<(int Id, string Metric, long Target)>> GoalsAsync(CancellationToken cancellationToken)
    {
        var stored = context.GameAchievements.AsNoTracking()
            .Where(goal => goal.GameKey == RocketLeagueLadder.GameKey && goal.Metric.StartsWith(RocketLeagueLadder.Prefix));
        if (await stored.CountAsync(cancellationToken) < RocketLeagueLadder.Goals.Count)
        {
            foreach (var goal in RocketLeagueLadder.Goals)
            {
                await context.Database.ExecuteSqlAsync(
                    $"""
                    INSERT INTO "GameAchievements" ("GameKey", "Metric", "Tier", "Target", "Difficulty")
                    VALUES ({goal.GameKey}, {goal.Metric}, {goal.Tier}, {goal.Target}, {goal.Difficulty.ToString()}) ON CONFLICT DO NOTHING
                    """,
                    cancellationToken);
            }
        }

        return (await stored.Select(goal => new { goal.Id, goal.Metric, goal.Target }).ToListAsync(cancellationToken))
            .Select(goal => (goal.Id, goal.Metric, goal.Target)).ToList();
    }
}
