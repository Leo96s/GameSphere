namespace GameSphere_backend.Features.Achievements;

public sealed record AchievementDto(
    int Id,
    string Metric,
    int Tier,
    long Target,
    AchievementDifficulty Difficulty,
    int Xp,
    long Progress,
    AchievementState State,
    DateTime? EarnedAt)
{
    public static AchievementDto From(GameAchievement achievement, long best, DateTime? earnedAt)
    {
        var progress = earnedAt is null ? Math.Min(best, achievement.Target) : achievement.Target;
        var state = earnedAt is not null ? AchievementState.Done : progress > 0 ? AchievementState.InProgress : AchievementState.Locked;
        return new AchievementDto(
            achievement.Id, achievement.Metric, achievement.Tier, achievement.Target, achievement.Difficulty,
            AchievementXp.Of(achievement.Difficulty), progress, state, earnedAt);
    }
}

public sealed record GameAchievementsDto(int Total, int Completed, IReadOnlyList<AchievementDto> Items);

public sealed record RecentAchievementDto(int GameId, string GameTitle, AchievementDto Achievement);

public sealed record PlayerProgressDto(long Xp, int Level, long XpInLevel, long XpForNextLevel, int Completed);
