using GameSphere_backend.Features.Steam;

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
    DateTime? EarnedAt,
    int Position,
    int Positions,
    SteamAchievementDto? Steam = null,
    string? Source = null)
{
    public static AchievementDto From(
        GameAchievement achievement, long best, DateTime? earnedAt, AchievementPosition position,
        SteamAchievement? steam = null, bool isRevealed = false,
        bool fromApp = false)
    {
        var progress = earnedAt is null ? Math.Min(best, achievement.Target) : achievement.Target;
        var state = earnedAt is not null ? AchievementState.Done : progress > 0 ? AchievementState.InProgress : AchievementState.Locked;
        return new AchievementDto(
            achievement.Id, achievement.Metric, achievement.Tier, achievement.Target, achievement.Difficulty,
            AchievementXp.Of(achievement.Difficulty), progress, state, earnedAt, position.Position, position.Positions,
            steam is null ? null : SteamAchievementDto.From(steam, earnedAt is not null, isRevealed || earnedAt is not null),
            achievement.Metric != SteamAchievementSets.Metric || earnedAt is null ? null : fromApp ? "app" : "steam");
    }
}

public sealed record SteamTextDto(string Pt, string En);

/// <summary>What Steam says about an achievement. A hidden one has no texts or image until the user earns it.</summary>
public sealed record SteamAchievementDto(SteamTextDto? Name, SteamTextDto? Description, string? IconUrl, double Percent, bool IsHidden)
{
    // Not the server that Steam gives in its answers, which does not have the images of newer achievements.
    private const string IconsAddress = "https://shared.akamai.steamstatic.com/community_assets/images/apps/";

    public static SteamAchievementDto From(SteamAchievement achievement, bool isDone, bool isRevealed)
    {
        if (achievement.IsHidden && !isRevealed)
        {
            return new SteamAchievementDto(null, null, null, achievement.Percent, IsHidden: true);
        }

        var icon = isDone ? achievement.Icon : achievement.IconGray;
        return new SteamAchievementDto(
            new SteamTextDto(achievement.NamePt, achievement.NameEn),
            achievement is { DescriptionPt: { } pt, DescriptionEn: { } en } ? new SteamTextDto(pt, en) : null,
            icon is null ? null : $"{IconsAddress}{achievement.AppId}/{icon}.jpg",
            achievement.Percent,
            achievement.IsHidden);
    }
}

/// <param name="IsOutsideSteamAccount">The official list comes from the record of a PC, and the game is not in a Steam account.</param>
public sealed record GameAchievementsDto(int Total, int Completed, IReadOnlyList<AchievementDto> Items, bool IsOutsideSteamAccount = false);

public sealed record RecentAchievementDto(int GameId, string GameTitle, AchievementDto Achievement);

public sealed record PlayerProgressDto(long Xp, int Level, long XpInLevel, long XpForNextLevel, int Completed);
