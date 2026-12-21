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
}
