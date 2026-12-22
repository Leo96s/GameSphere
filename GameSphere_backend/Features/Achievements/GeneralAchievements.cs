using GameSphere_backend.Data;
using GameSphere_backend.Features.Steam;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Achievements;

public sealed record GeneralGoalDto(long Target, int Tier, int Xp);

/// <summary>One counter of the library with its goals.</summary>
/// <param name="Value">How much of it the library has, also above the last goal.</param>
/// <param name="Tier">
/// The highest tier whose goals are all reached, or 0: 1 bronze, 2 silver, 3 gold, 4 platinum, 5 diamond, 6 epic, 7 legendary, 8 unique
/// and 9 god gamer.
/// </param>
public sealed record GeneralAchievementDto(string Id, long Value, int Tier, int EarnedXp, int TotalXp, IReadOnlyList<GeneralGoalDto> Goals)
{
    public static GeneralAchievementDto From(string id, long value)
    {
        var goals = GeneralAchievements.Goals.Where(goal => goal.Metric == id)
            .Select(goal => new GeneralGoalDto(goal.Target, goal.Tier, AchievementXp.Of(goal.Difficulty)))
            .ToList();
        // Targets and tiers go up together, so every tier below the one of the first missing goal is complete.
        var missing = goals.FirstOrDefault(goal => value < goal.Target);
        var tier = goals.Where(goal => missing is null || goal.Tier < missing.Tier).Select(goal => goal.Tier).DefaultIfEmpty().Max();
        return new GeneralAchievementDto(
            id, value, tier, goals.Where(goal => value >= goal.Target).Sum(goal => goal.Xp), goals.Sum(goal => goal.Xp), goals);
    }
}

/// <summary>
/// Achievements for the whole library, by games, total hours, complete games and dedicated games. Worked out on each read, so there is
/// nothing stored that could disagree with the library.
/// </summary>
public sealed class GeneralAchievements(AppDbContext context, HourAchievements hourAchievements)
{
    // Adding a game without playing it must not give XP.
    private const int MinutesToCount = 60;
    private const int MinutesOfDedicatedGame = 100 * 60;

    // The tier is that of the medals. With two goals in one tier, the tier is earned with the second.
    internal static readonly (string Metric, long Target, AchievementDifficulty Difficulty, int Tier)[] Goals =
    [
        ("games", 5, AchievementDifficulty.Easy, 1), ("games", 10, AchievementDifficulty.Easy, 2),
        ("games", 25, AchievementDifficulty.Medium, 3), ("games", 50, AchievementDifficulty.Medium, 4),
        ("games", 100, AchievementDifficulty.Hard, 5), ("games", 200, AchievementDifficulty.Epic, 6),
        ("games", 300, AchievementDifficulty.Epic, 6), ("games", 500, AchievementDifficulty.Legendary, 7),
        ("games", 750, AchievementDifficulty.Legendary, 7), ("games", 1000, AchievementDifficulty.Unique, 8),
        ("games", 2000, AchievementDifficulty.Unique, 8), ("games", 5000, AchievementDifficulty.GodGamer, 9),
        ("games", 10_000, AchievementDifficulty.GodGamer, 9),
        ("totalHours", 50, AchievementDifficulty.Easy, 1), ("totalHours", 100, AchievementDifficulty.Easy, 1),
        ("totalHours", 250, AchievementDifficulty.Medium, 2), ("totalHours", 500, AchievementDifficulty.Medium, 3),
        ("totalHours", 1000, AchievementDifficulty.Hard, 4), ("totalHours", 2500, AchievementDifficulty.Hard, 5),
        ("totalHours", 5000, AchievementDifficulty.Epic, 6), ("totalHours", 10_000, AchievementDifficulty.Epic, 6),
        ("totalHours", 20_000, AchievementDifficulty.Legendary, 7), ("totalHours", 50_000, AchievementDifficulty.Unique, 8),
        ("totalHours", 100_000, AchievementDifficulty.GodGamer, 9),
        ("completeGames", 1, AchievementDifficulty.Medium, 1), ("completeGames", 3, AchievementDifficulty.Hard, 2),
        ("completeGames", 5, AchievementDifficulty.Hard, 3), ("completeGames", 10, AchievementDifficulty.Epic, 6),
        ("completeGames", 25, AchievementDifficulty.Legendary, 7), ("completeGames", 50, AchievementDifficulty.Unique, 8),
        ("completeGames", 100, AchievementDifficulty.GodGamer, 9),
        ("dedicatedGames", 1, AchievementDifficulty.Medium, 1), ("dedicatedGames", 3, AchievementDifficulty.Hard, 2),
        ("dedicatedGames", 5, AchievementDifficulty.Hard, 3), ("dedicatedGames", 10, AchievementDifficulty.Epic, 6),
        ("dedicatedGames", 25, AchievementDifficulty.Legendary, 7), ("dedicatedGames", 50, AchievementDifficulty.Unique, 8),
        ("dedicatedGames", 100, AchievementDifficulty.GodGamer, 9),
    ];

    public async Task<IReadOnlyList<GeneralAchievementDto>> ListAsync(int userId, CancellationToken cancellationToken)
    {
        var games = await context.LibraryEntries.AsNoTracking()
            .Where(entry => entry.UserId == userId)
            .Select(entry => new
            {
                entry.Id,
                entry.Title,
                entry.CatalogGameId,
                entry.SteamAppId,
                Minutes = entry.PlayTimes.Where(record => record.Source == entry.SelectedPlayTimeSource).Sum(record => (long)record.Minutes),
            })
            .ToListAsync(cancellationToken);
        // The same game twice in the library counts once, with the higher hours.
        var copies = RepeatedGames
            .Group(games, game => game.CatalogGameId, game => game.Title, game => game.SteamAppId, hourAchievements)
            .ToList();
        var played = copies
            .Select(group => group.Max(game => game.Minutes))
            .Where(minutes => minutes >= MinutesToCount)
            .ToList();

        var keys = games.Where(game => game.SteamAppId is not null).Select(game => SteamAchievementSets.KeyOf(game.SteamAppId!.Value)).Distinct().ToList();
        var sizes = await context.GameAchievements
            .Where(achievement => keys.Contains(achievement.GameKey) && achievement.Metric == SteamAchievementSets.Metric)
            .GroupBy(achievement => achievement.GameKey)
            .Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(group => group.Key, group => group.Count, cancellationToken);
        var earned = (await context.EarnedAchievements
                .Where(candidate => candidate.LibraryEntry!.UserId == userId && candidate.GameAchievement!.Metric == SteamAchievementSets.Metric)
                .Select(candidate => new { candidate.LibraryEntryId, candidate.GameAchievementId, candidate.GameAchievement!.GameKey })
                .ToListAsync(cancellationToken))
            .ToLookup(candidate => (candidate.LibraryEntryId, candidate.GameKey), candidate => candidate.GameAchievementId);
        // Copies of the game with the same Steam game complete its set together.
        var complete = copies.Count(group => group
            .Where(game => game.SteamAppId is not null)
            .GroupBy(game => SteamAchievementSets.KeyOf(game.SteamAppId!.Value))
            .Any(linked => sizes.TryGetValue(linked.Key, out var size)
                && linked.SelectMany(game => earned[(game.Id, linked.Key)]).Distinct().Count() == size));
        var values = new Dictionary<string, long>
        {
            ["games"] = played.Count,
            ["totalHours"] = played.Sum() / 60,
            ["completeGames"] = complete,
            ["dedicatedGames"] = played.Count(minutes => minutes >= MinutesOfDedicatedGame),
        };

        return values.Select(pair => GeneralAchievementDto.From(pair.Key, pair.Value)).ToList();
    }
}
