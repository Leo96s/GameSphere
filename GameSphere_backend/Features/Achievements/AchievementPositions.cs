using GameSphere_backend.Data;
using GameSphere_backend.Features.Steam;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Achievements;

/// <summary>Where a goal is among those of its measure in its game, from the lowest, and how many they are.</summary>
public readonly record struct AchievementPosition(int Position, int Positions)
{
    /// <summary>That of an official Steam achievement, which is not a step of a scale.</summary>
    public static readonly AchievementPosition Alone = new(1, 1);
}

/// <summary>
/// The one place that says the positions of goals. The tiers have holes, and those that Steam already asks for
/// do not count unless the entry earned them, as in the list of the game.
/// </summary>
public static class AchievementPositions
{
    /// <summary>One query, however many goals and games there are. Call it after what changes them was stored.</summary>
    /// <returns>
    /// A function of the entry and the goal, for the goals that were given. One that stopped counting after it was read
    /// is at zero of zero, which shows no numeral.
    /// </returns>
    public static async Task<Func<int, GameAchievement, AchievementPosition>> ReadAsync(
        AppDbContext context, IEnumerable<(int EntryId, GameAchievement Goal)> asked, CancellationToken cancellationToken)
    {
        var scaled = asked.Where(item => item.Goal.Metric != SteamAchievementSets.Metric).ToList();
        if (scaled.Count == 0)
        {
            return (_, _) => AchievementPosition.Alone;
        }

        var entryIds = scaled.Select(item => item.EntryId).Distinct().ToList();
        var gameKeys = scaled.Select(item => item.Goal.GameKey).Distinct().ToList();
        var metrics = scaled.Select(item => item.Goal.Metric).Distinct().ToList();
        var withSets = SteamAchievementSets.GamesWithSets(context);
        var rows = await (
            from entry in context.LibraryEntries
            from goal in context.GameAchievements
            where entryIds.Contains(entry.Id) && gameKeys.Contains(goal.GameKey) && metrics.Contains(goal.Metric)
                && (context.EarnedAchievements.Any(earned => earned.LibraryEntryId == entry.Id && earned.GameAchievementId == goal.Id)
                    || !context.SteamRepeats.Any(repeat => repeat.AppId == entry.SteamAppId && repeat.GameAchievementId == goal.Id
                        && withSets.Any(found => found.Id == entry.Id)))
            select new { EntryId = entry.Id, goal.Id, goal.GameKey, goal.Metric, goal.Target, goal.Tier })
            .ToListAsync(cancellationToken);
        var positions = rows.GroupBy(row => (row.EntryId, row.GameKey, row.Metric))
            .SelectMany(scale => scale.OrderBy(row => row.Target).ThenBy(row => row.Tier)
                .Select((row, index) => (Key: (row.EntryId, row.Id), Value: new AchievementPosition(index + 1, scale.Count()))))
            .ToDictionary(item => item.Key, item => item.Value);
        return (entryId, goal) => goal.Metric == SteamAchievementSets.Metric
            ? AchievementPosition.Alone
            : positions.GetValueOrDefault((entryId, goal.Id));
    }
}
