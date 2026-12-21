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
}
