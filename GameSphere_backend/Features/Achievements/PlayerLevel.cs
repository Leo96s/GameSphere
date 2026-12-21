namespace GameSphere_backend.Features.Achievements;

/// <summary>Level 1 costs 200 XP to pass and each level after it costs 50 more.</summary>
public sealed record PlayerLevel(int Level, long XpInLevel, long XpForNextLevel)
{
    private const int FirstLevelCost = 200;
    private const int ExtraCostPerLevel = 50;

    public static PlayerLevel From(long xp)
    {
        var level = 1;
        long cost = FirstLevelCost;
        while (xp >= cost)
        {
            xp -= cost;
            cost += ExtraCostPerLevel;
            level++;
        }

        return new PlayerLevel(level, xp, cost);
    }
}
