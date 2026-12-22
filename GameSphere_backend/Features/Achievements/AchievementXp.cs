namespace GameSphere_backend.Features.Achievements;

public static class AchievementXp
{
    public static int Of(AchievementDifficulty difficulty) => difficulty switch
    {
        AchievementDifficulty.Easy => 50,
        AchievementDifficulty.Medium => 100,
        AchievementDifficulty.Hard => 250,
        AchievementDifficulty.Epic => 600,
        AchievementDifficulty.Legendary => 1200,
        AchievementDifficulty.Unique => 2500,
        AchievementDifficulty.GodGamer => 5000,
        _ => throw new ArgumentOutOfRangeException(nameof(difficulty)),
    };
}
