using System.ComponentModel.DataAnnotations;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Library;

namespace GameSphere_backend.Features.PlaySessions;

public sealed class PlaySessionRequest
{
    [Required]
    public DateTimeOffset? StartedAt { get; set; }

    /// <summary>The whole time of the session until now.</summary>
    [Required]
    public int? Minutes { get; set; }
}

public sealed record PlaySessionDto(PlayTimeDto PlayTime, IReadOnlyList<AchievementDto> Unlocked);
