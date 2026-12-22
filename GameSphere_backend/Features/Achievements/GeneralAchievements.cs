using GameSphere_backend.Data;
using GameSphere_backend.Features.Steam;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Achievements;

/// <summary>
/// Achievements for the whole library, by games, total hours, complete games and dedicated games. Worked out on each read, so there is
/// nothing stored that could disagree with the library.
/// </summary>
public sealed class GeneralAchievements(AppDbContext context, HourAchievements hourAchievements)
{
    // Adding a game without playing it must not give XP.
    private const int MinutesToCount = 60;
    private const int MinutesOfDedicatedGame = 100 * 60;

    private static readonly (string Metric, long Target, AchievementDifficulty Difficulty)[] Goals =
    [
        ("games", 5, AchievementDifficulty.Easy), ("games", 10, AchievementDifficulty.Easy), ("games", 25, AchievementDifficulty.Medium),
        ("games", 50, AchievementDifficulty.Medium), ("games", 100, AchievementDifficulty.Hard), ("games", 200, AchievementDifficulty.Epic),
        ("games", 300, AchievementDifficulty.Epic), ("games", 500, AchievementDifficulty.Legendary), ("games", 750, AchievementDifficulty.Legendary),
        ("games", 1000, AchievementDifficulty.Unique), ("games", 2000, AchievementDifficulty.Unique),
        ("games", 5000, AchievementDifficulty.GodGamer), ("games", 10_000, AchievementDifficulty.GodGamer),
        ("totalHours", 50, AchievementDifficulty.Easy), ("totalHours", 100, AchievementDifficulty.Easy), ("totalHours", 250, AchievementDifficulty.Medium),
        ("totalHours", 500, AchievementDifficulty.Medium), ("totalHours", 1000, AchievementDifficulty.Hard), ("totalHours", 2500, AchievementDifficulty.Hard),
        ("totalHours", 5000, AchievementDifficulty.Epic), ("totalHours", 10_000, AchievementDifficulty.Epic),
        ("totalHours", 20_000, AchievementDifficulty.Legendary), ("totalHours", 50_000, AchievementDifficulty.Unique),
        ("totalHours", 100_000, AchievementDifficulty.GodGamer),
        ("completeGames", 1, AchievementDifficulty.Medium), ("completeGames", 3, AchievementDifficulty.Hard),
        ("completeGames", 5, AchievementDifficulty.Hard), ("completeGames", 10, AchievementDifficulty.Epic),
        ("completeGames", 25, AchievementDifficulty.Legendary), ("completeGames", 50, AchievementDifficulty.Unique),
        ("completeGames", 100, AchievementDifficulty.GodGamer),
        ("dedicatedGames", 1, AchievementDifficulty.Medium), ("dedicatedGames", 3, AchievementDifficulty.Hard),
        ("dedicatedGames", 5, AchievementDifficulty.Hard), ("dedicatedGames", 10, AchievementDifficulty.Epic),
        ("dedicatedGames", 25, AchievementDifficulty.Legendary), ("dedicatedGames", 50, AchievementDifficulty.Unique),
        ("dedicatedGames", 100, AchievementDifficulty.GodGamer),
    ];

    public async Task<IReadOnlyList<AchievementDto>> ListAsync(int userId, CancellationToken cancellationToken)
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

        return Goals.Select((goal, index) =>
        {
            var value = values[goal.Metric];
            var state = value >= goal.Target ? AchievementState.Done : value > 0 ? AchievementState.InProgress : AchievementState.Locked;
            return new AchievementDto(
                index + 1, goal.Metric, index + 1, goal.Target, goal.Difficulty, AchievementXp.Of(goal.Difficulty),
                Math.Min(value, goal.Target), state, EarnedAt: null);
        }).ToList();
    }
}
