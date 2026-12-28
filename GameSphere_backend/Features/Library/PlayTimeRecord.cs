namespace GameSphere_backend.Features.Library;

/// <summary>The hours that one source reports for a game.</summary>
public sealed class PlayTimeRecord
{
    public const int MaxMinutes = 100_000 * 60;

    public int Id { get; set; }

    public int LibraryEntryId { get; set; }

    public PlayTimeSource Source { get; set; }

    public int Minutes { get; set; }

    public DateTime RecordedAt { get; set; }

    /// <summary>Only for the hours of the app: they count the same time as Steam, so Steam raises them and they are never added.</summary>
    public bool FollowsSteam { get; set; }

    /// <summary>Only for the hours of the app: they have the hours of Epic, so they leave with them.</summary>
    public bool FollowsEpic { get; set; }

    /// <summary>Only for the hours of the app: the number that the time of the sessions is added to.</summary>
    public int AnchorMinutes { get; set; }

    /// <summary>When that number was true, so only later time is added. Null to add all the time of the sessions.</summary>
    public DateTime? AnchorAt { get; set; }
}
