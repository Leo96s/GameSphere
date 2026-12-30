using GameSphere_backend.Features.Library;

namespace GameSphere_backend.Features.Saves;

/// <summary>One stored version of a game save.</summary>
public sealed class SaveFile
{
    public const int MaxFileNameLength = 255;

    public int Id { get; set; }

    public int LibraryEntryId { get; set; }

    public LibraryEntry? LibraryEntry { get; set; }

    public int Version { get; set; }

    /// <summary>The name sent by the user. Only shown, never used as a path.</summary>
    public required string FileName { get; set; }

    /// <summary>The generated name of the file in the storage.</summary>
    public Guid StorageKey { get; set; }

    public long SizeBytes { get; set; }

    public DateTime UploadedAt { get; set; }

    /// <summary>The reader that knew this save, or null while there is none.</summary>
    public string? ReaderId { get; set; }

    /// <summary>The revision of the readers that tried this save.</summary>
    public int ReadRevision { get; set; }

    /// <summary>The date of the file on the device of the user, when it was sent and can be true.</summary>
    public DateTime? FileModifiedAt { get; set; }

    /// <summary>Why no reader knows this save, or null when one does or it was not tried.</summary>
    public string? UnreadReason { get; set; }

    public List<SaveMetric> Metrics { get; set; } = [];
}
