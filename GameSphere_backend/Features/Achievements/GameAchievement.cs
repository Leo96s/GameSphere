namespace GameSphere_backend.Features.Achievements;

/// <summary>
/// An achievement of a game, shared by every user that has the game. It is created once and never
/// changes, and it has no data of the users.
/// </summary>
public sealed class GameAchievement
{
    public int Id { get; set; }

    /// <summary>See <see cref="GameKeys"/>.</summary>
    public required string GameKey { get; set; }

    public required string Metric { get; set; }

    /// <summary>The position between the achievements of the same metric, from 1.</summary>
    public int Tier { get; set; }

    public long Target { get; set; }

    public AchievementDifficulty Difficulty { get; set; }
}
