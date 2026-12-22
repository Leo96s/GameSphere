using GameSphere_backend.Features.Catalog;

namespace GameSphere_backend.Features.Achievements;

/// <summary>The hour goals of a game. A long game has more of them than a short one.</summary>
public static class HourLadder
{
    public const string Metric = "hours";
    private const int UnknownLast = 200;
    private const int ShortestLast = 10;
    // Only short games have the first two goals. In a long one they would say nothing.
    private const int LongestShortGame = 100;
    private const int FirstOfLongGames = 10;

    private static readonly (int Hours, AchievementDifficulty Difficulty)[] All =
    [
        (2, AchievementDifficulty.Easy), (5, AchievementDifficulty.Easy), (10, AchievementDifficulty.Easy), (30, AchievementDifficulty.Easy),
        (50, AchievementDifficulty.Medium), (80, AchievementDifficulty.Medium), (100, AchievementDifficulty.Medium), (150, AchievementDifficulty.Medium),
        (200, AchievementDifficulty.Hard), (500, AchievementDifficulty.Hard),
        (750, AchievementDifficulty.Epic), (1000, AchievementDifficulty.Epic), (2000, AchievementDifficulty.Legendary), (5000, AchievementDifficulty.Unique),
    ];

    /// <summary>The tier of a goal is its place in the whole scale, so a game can get more goals later.</summary>
    public static IEnumerable<GameAchievement> For(string gameKey, CatalogGame? game)
    {
        var last = LastGoal(game);
        return All
            .Select((step, index) => (step.Hours, step.Difficulty, Tier: index + 1))
            .Where(step => step.Hours <= last && (last <= LongestShortGame || step.Hours >= FirstOfLongGames))
            .Select(step => new GameAchievement { GameKey = gameKey, Metric = Metric, Tier = step.Tier, Target = step.Hours, Difficulty = step.Difficulty });
    }

    /// <summary>The first goal that is at least twice the time to complete the game with its add-ons.</summary>
    private static int LastGoal(CatalogGame? game)
    {
        if (game?.IsEndless == true)
        {
            return All[^1].Hours;
        }

        if ((game?.CompleteMinutes ?? game?.NormalMinutes ?? game?.StoryMinutes) is not { } minutes)
        {
            return UnknownLast;
        }

        var hours = 2 * (minutes + game!.AddOns.Sum(addOn => (long)addOn.Minutes)) / 60.0;
        return Math.Max(ShortestLast, All.Select(step => step.Hours).FirstOrDefault(step => step >= hours, All[^1].Hours));
    }
}
