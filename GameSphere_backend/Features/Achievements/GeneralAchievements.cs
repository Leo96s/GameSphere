using GameSphere_backend.Data;
using Microsoft.EntityFrameworkCore;

namespace GameSphere_backend.Features.Achievements;

/// <summary>
/// Achievements for the whole library, by games and total hours. Worked out on each read, so there is
/// nothing stored that could disagree with the library.
/// </summary>
public sealed class GeneralAchievements(AppDbContext context, HourAchievements hourAchievements)
{
    // Adding a game without playing it must not give XP.
    private const int MinutesToCount = 60;

    private static readonly (string Metric, long Target, AchievementDifficulty Difficulty)[] Goals =
    [
        ("games", 5, AchievementDifficulty.Easy), ("games", 10, AchievementDifficulty.Easy), ("games", 25, AchievementDifficulty.Medium),
        ("games", 50, AchievementDifficulty.Medium), ("games", 100, AchievementDifficulty.Hard), ("games", 200, AchievementDifficulty.Epic),
        ("totalHours", 50, AchievementDifficulty.Easy), ("totalHours", 100, AchievementDifficulty.Easy), ("totalHours", 250, AchievementDifficulty.Medium),
        ("totalHours", 500, AchievementDifficulty.Medium), ("totalHours", 1000, AchievementDifficulty.Hard), ("totalHours", 2500, AchievementDifficulty.Hard),
        ("totalHours", 5000, AchievementDifficulty.Epic), ("totalHours", 10_000, AchievementDifficulty.Epic),
    ];

    public async Task<IReadOnlyList<AchievementDto>> ListAsync(int userId, CancellationToken cancellationToken)
    {
        var games = await context.LibraryEntries.AsNoTracking()
            .Where(entry => entry.UserId == userId)
            .Select(entry => new
            {
                entry.Title,
                entry.CatalogGameId,
                Minutes = entry.PlayTimes.Where(record => record.Source == entry.SelectedPlayTimeSource).Sum(record => (long)record.Minutes),
            })
            .ToListAsync(cancellationToken);
        // The same game twice in the library counts once, with the higher hours.
        var played = games
            .GroupBy(game => hourAchievements.KeyOf(game.CatalogGameId, game.Title))
            .Select(group => group.Max(game => game.Minutes))
            .Where(minutes => minutes >= MinutesToCount)
            .ToList();
        var hours = played.Sum() / 60;

        return Goals.Select((goal, index) =>
        {
            long value = goal.Metric == "games" ? played.Count : hours;
            var state = value >= goal.Target ? AchievementState.Done : value > 0 ? AchievementState.InProgress : AchievementState.Locked;
            return new AchievementDto(
                index + 1, goal.Metric, index + 1, goal.Target, goal.Difficulty, AchievementXp.Of(goal.Difficulty),
                Math.Min(value, goal.Target), state, EarnedAt: null);
        }).ToList();
    }
}
