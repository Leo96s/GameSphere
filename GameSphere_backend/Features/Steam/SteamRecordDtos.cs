using System.ComponentModel.DataAnnotations;
using GameSphere_backend.Features.Achievements;

namespace GameSphere_backend.Features.Steam;

/// <summary>One achievement that the record on a PC says was earned.</summary>
public sealed class SteamRecordAchievement
{
    // A blank one is in no list: it is ignored, and the others of the request still count.
    [Required(AllowEmptyStrings = true), StringLength(SteamAchievement.MaxApiNameLength)]
    public string? Name { get; set; }

    public DateTimeOffset? UnlockedAt { get; set; }
}

/// <summary>A null in the list is a bad request, as in the installed games.</summary>
public sealed class NoNullItemsAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) =>
        value is not System.Collections.IEnumerable items || items.Cast<object?>().All(item => item is not null);
}

public sealed class SteamRecordRequest
{
    public const int MaxAchievements = 500;

    [Required, Range(1, int.MaxValue)]
    public int? SteamAppId { get; set; }

    [Required, MaxLength(MaxAchievements), NoNullItems]
    public List<SteamRecordAchievement>? Achievements { get; set; }
}

/// <param name="Earned">What was earned now, for the notice of the app.</param>
/// <param name="Ignored">The names that are not in the official list of the game.</param>
public sealed record SteamRecordDto(IReadOnlyList<AchievementDto> Earned, int Ignored);
