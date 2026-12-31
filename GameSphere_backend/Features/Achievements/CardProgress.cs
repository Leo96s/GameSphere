using GameSphere_backend.Data;
using GameSphere_backend.Features.RocketLeague;
using GameSphere_backend.Features.Steam;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Achievements;

/// <summary>What the card of a game needs to say how many of its achievements are done.</summary>
public sealed record CardGame(int Id, string? GameKey, string Title, int? CatalogGameId);

public sealed record CardCount(int Completed, int Total);

/// <summary>
/// Counts the achievements of each game of a library. The cards and the medals both use it, so that
/// they can never disagree about a game with every achievement done.
/// </summary>
public sealed class CardProgress(AppDbContext context, GameKeys gameKeys, HourAchievements hourAchievements)
{
    /// <summary>Reads all the given games with a fixed number of queries, however many games there are.</summary>
    public async Task<Dictionary<int, CardCount>> ReadAsync(IReadOnlyList<CardGame> games, CancellationToken cancellationToken)
    {
        var ids = games.Select(game => game.Id).ToList();
        var keys = games.ToDictionary(game => game.Id, game => game.GameKey ?? gameKeys.FromTitle(game.Title));
        var hourKeys = games.ToDictionary(game => game.Id, game => hourAchievements.KeyOf(game.CatalogGameId, game.Title));
        var usedKeys = keys.Values.Distinct().ToList();
        var usedHourKeys = hourKeys.Values.Distinct().ToList();
        var hourTotals = await context.GameAchievements
            .Where(achievement => usedHourKeys.Contains(achievement.GameKey)
                && (achievement.Metric == HourLadder.Metric || achievement.Metric.StartsWith(RocketLeagueLadder.Prefix)))
            .GroupBy(achievement => achievement.GameKey)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        var totals = await context.GameAchievements
            .Where(achievement => usedKeys.Contains(achievement.GameKey) && achievement.Metric != HourLadder.Metric
                && !achievement.Metric.StartsWith(RocketLeagueLadder.Prefix))
            .GroupBy(achievement => achievement.GameKey)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        var withSets = await SteamAchievementSets.GamesWithSets(context).Where(entry => ids.Contains(entry.Id))
            .ToDictionaryAsync(entry => entry.Id, entry => SteamAchievementSets.KeyOf(entry.SteamAppId!.Value), cancellationToken);
        var steamKeys = withSets.Values.Distinct().ToList();
        var steamTotals = await context.GameAchievements
            .Where(achievement => steamKeys.Contains(achievement.GameKey) && achievement.Metric == SteamAchievementSets.Metric)
            .GroupBy(achievement => achievement.GameKey)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        // Those that Steam already asks for do not show, unless earned.
        var repeats = steamKeys.Count == 0
            ? []
            : await context.SteamRepeats
                .Join(context.GameAchievements, repeat => repeat.GameAchievementId, goal => goal.Id,
                    (repeat, goal) => new { repeat.AppId, goal.GameKey, goal.Id })
                .Where(repeat => usedKeys.Contains(repeat.GameKey))
                .ToListAsync(cancellationToken);
        var repeated = repeats.Select(repeat => repeat.Id).ToList();
        var kept = repeated.Count == 0
            ? []
            : (await context.EarnedAchievements
                .Where(earned => ids.Contains(earned.LibraryEntryId) && repeated.Contains(earned.GameAchievementId))
                .Select(earned => new { earned.LibraryEntryId, earned.GameAchievementId })
                .ToListAsync(cancellationToken))
                .Select(earned => (earned.LibraryEntryId, earned.GameAchievementId))
                .ToHashSet();
        var completed = await context.EarnedAchievements
            .Where(earned => ids.Contains(earned.LibraryEntryId))
            .GroupBy(earned => earned.LibraryEntryId)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);

        return games.ToDictionary(game => game.Id, game => new CardCount(
            completed.GetValueOrDefault(game.Id),
            totals.GetValueOrDefault(keys[game.Id]) + hourTotals.GetValueOrDefault(hourKeys[game.Id])
                + (withSets.TryGetValue(game.Id, out var steamKey) ? steamTotals.GetValueOrDefault(steamKey) : 0)
                - repeats.Count(repeat => withSets.GetValueOrDefault(game.Id) == SteamAchievementSets.KeyOf(repeat.AppId)
                    && repeat.GameKey == keys[game.Id] && !kept.Contains((game.Id, repeat.Id)))));
    }
}
