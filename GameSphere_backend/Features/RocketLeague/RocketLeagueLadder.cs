using GameSphere_backend.Features.Achievements;

namespace GameSphere_backend.Features.RocketLeague;

/// <summary>
/// The goals of Rocket League. They are fixed and our own. Totals go up to Unique, and what is done in one match
/// goes up to Legendary.
/// </summary>
public static class RocketLeagueLadder
{
    public const int CatalogGameId = 11198;
    public const string Prefix = "rl:";
    public static readonly string GameKey = $"igdb:{CatalogGameId}";

    // Two goals for each of the first four difficulties, and then one for each.
    private static readonly AchievementDifficulty[] OfTotals =
    [
        AchievementDifficulty.Easy, AchievementDifficulty.Easy, AchievementDifficulty.Medium, AchievementDifficulty.Medium,
        AchievementDifficulty.Hard, AchievementDifficulty.Hard, AchievementDifficulty.Epic, AchievementDifficulty.Epic,
        AchievementDifficulty.Legendary, AchievementDifficulty.Unique,
    ];

    private static readonly AchievementDifficulty[] OfOneMatch =
    [
        AchievementDifficulty.Easy, AchievementDifficulty.Medium, AchievementDifficulty.Hard, AchievementDifficulty.Epic,
        AchievementDifficulty.Legendary,
    ];

    private static readonly (string Metric, long[] Targets)[] Totals =
    [
        ("wins", [1, 10, 50, 100, 250, 500, 1000, 2000, 5000, 10_000]),
        ("goals", [1, 25, 100, 250, 500, 1000, 2500, 5000, 10_000, 25_000]),
        ("mvps", [1, 10, 50, 100, 250, 500, 1000, 2000, 3500, 7500]),
        ("saves", [1, 25, 100, 250, 500, 1000, 2500, 5000, 10_000, 25_000]),
        ("shots", [10, 50, 250, 500, 1000, 2500, 5000, 10_000, 20_000, 50_000]),
        ("assists", [1, 10, 50, 100, 250, 500, 1000, 2000, 5000, 10_000]),
        ("demos", [1, 10, 50, 100, 250, 500, 1000, 2500, 5000, 10_000]),
        ("overtimeWins", [1, 3, 10, 25, 50, 100, 200, 350, 500, 1000]),
        ("hatTricks", [1, 3, 10, 25, 50, 100, 200, 350, 500, 1000]),
        ("epicSaves", [1, 10, 50, 100, 250, 500, 1000, 2000, 3500, 7500]),
        ("aerialGoals", [1, 5, 25, 50, 100, 250, 500, 1000, 2000, 5000]),
        ("overtimeGoals", [1, 3, 10, 25, 50, 100, 200, 350, 500, 1000]),
        ("bicycleHits", [1, 5, 25, 50, 100, 250, 500, 1000, 2000, 5000]),
    ];

    private static readonly (string Metric, long[] Targets)[] OneMatch =
    [
        ("matchGoals", [2, 3, 5, 7, 10]),
        ("matchSaves", [3, 5, 8, 12, 15]),
        ("matchAssists", [2, 3, 5, 7, 10]),
        ("matchScore", [300, 500, 800, 1100, 1500]),
        ("matchDemos", [2, 4, 6, 10, 15]),
    ];

    public static readonly IReadOnlyList<GameAchievement> Goals =
        [.. Totals.SelectMany(set => Steps(set, OfTotals)), .. OneMatch.SelectMany(set => Steps(set, OfOneMatch))];

    private static IEnumerable<GameAchievement> Steps((string Metric, long[] Targets) set, AchievementDifficulty[] difficulties) =>
        set.Targets.Select((target, index) => new GameAchievement
        {
            GameKey = GameKey, Metric = Prefix + set.Metric, Tier = index + 1, Target = target, Difficulty = difficulties[index],
        });
}
