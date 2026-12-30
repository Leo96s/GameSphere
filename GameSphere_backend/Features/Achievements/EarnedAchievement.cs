using GameSphere_backend.Features.Library;

namespace GameSphere_backend.Features.Achievements;

/// <summary>
/// An achievement completed in one game of a library. It is never removed by an older save, only
/// with the game. The XP is always calculated from these records.
/// </summary>
public sealed class EarnedAchievement
{
    public int LibraryEntryId { get; set; }

    public LibraryEntry? LibraryEntry { get; set; }

    public int GameAchievementId { get; set; }

    public GameAchievement? GameAchievement { get; set; }

    public DateTime EarnedAt { get; set; }

    /// <summary>An official achievement that the app of a PC gave and that Steam did not give. False is from Steam.</summary>
    public bool FromApp { get; set; }
}
