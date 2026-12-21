namespace GameSphere_backend.Features.Achievements;

/// <summary>
/// Draws the achievements of a game. Each metric brings its own, so a game with more information
/// gets more achievements.
/// </summary>
public static class AchievementGenerator
{
    private static readonly double[] Variations = [0.8, 0.85, 0.9, 0.95, 1];

    public static IReadOnlyList<GameAchievement> Generate(string gameKey, IEnumerable<string> metrics, Random random) =>
        metrics.Where(MetricLadders.All.ContainsKey).SelectMany(metric => Draw(gameKey, metric, random)).ToList();

    private static IEnumerable<GameAchievement> Draw(string gameKey, string metric, Random random)
    {
        var tier = 0;
        long previous = 0;
        foreach (var (difficulty, highest) in MetricLadders.All[metric].Steps)
        {
            // Never above the highest target, and always above the achievement before it.
            var target = Math.Max(previous + 1, Round(highest * Variations[random.Next(Variations.Length)]));
            yield return new GameAchievement { GameKey = gameKey, Metric = metric, Tier = ++tier, Target = target, Difficulty = difficulty };
            previous = target;
        }
    }

    /// <summary>Keeps two significant digits, so that the targets are easy to read.</summary>
    private static long Round(double value)
    {
        long unit = 1;
        while (value / unit >= 100)
        {
            unit *= 10;
        }

        return (long)(value / unit) * unit;
    }
}
