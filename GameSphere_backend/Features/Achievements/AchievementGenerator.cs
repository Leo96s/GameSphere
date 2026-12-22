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

    /// <summary>The last steps that a stored set does not have yet, after those it has.</summary>
    public static IReadOnlyList<GameAchievement> Extend(string gameKey, IEnumerable<GameAchievement> stored, Random random) =>
        stored.Where(achievement => MetricLadders.All.ContainsKey(achievement.Metric))
            .GroupBy(achievement => achievement.Metric)
            .SelectMany(group => Draw(gameKey, group.Key, random, group.MaxBy(achievement => achievement.Tier)))
            .ToList();

    private static IEnumerable<GameAchievement> Draw(string gameKey, string metric, Random random, GameAchievement? last = null)
    {
        var tier = last?.Tier ?? 0;
        var previous = last?.Target ?? 0;
        var ladder = MetricLadders.All[metric];
        foreach (var (difficulty, highest) in ladder.Steps.Skip(tier))
        {
            // Never above the highest target, and always above the achievement before it.
            var target = ladder.FixedTargets
                ? highest
                : Math.Max(previous + 1, Round(highest * Variations[random.Next(Variations.Length)]));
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
