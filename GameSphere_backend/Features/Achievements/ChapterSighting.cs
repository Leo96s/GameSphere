using GameSphere_backend.Features.Library;

namespace GameSphere_backend.Features.Achievements;

/// <summary>A furthest chapter that the saves of one file of a game reached, only as an impression of its name.</summary>
public sealed class ChapterSighting
{
    public int Id { get; set; }

    public int LibraryEntryId { get; set; }

    public LibraryEntry? LibraryEntry { get; set; }

    public required string FileName { get; set; }

    public required string Chapter { get; set; }

    /// <summary>The furthest one of the same file before this one, when a newer save proved that it was passed.</summary>
    public string? Previous { get; set; }

    /// <summary>The date of the newest save file with this chapter, or null when no date is known.</summary>
    public DateTime? SavedAt { get; set; }

    /// <summary>The counters and marks of the newest save with this chapter, as JSON, to tell a new playthrough.</summary>
    public required string Totals { get; set; }

    /// <summary>The highest of a file is where it is now.</summary>
    public int Turn { get; set; }
}
