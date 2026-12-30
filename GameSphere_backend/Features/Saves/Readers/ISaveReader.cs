namespace GameSphere_backend.Features.Saves.Readers;

/// <summary>
/// What could be read from a save: named numbers and nothing else. The game title is null when the
/// format does not say which game it is. <c>AwaitsKey</c> is set when more could be read with a key that the server does
/// not have, so the save is read again later.
/// </summary>
public sealed record SaveReading(string ReaderId, string? GameTitle, IReadOnlyDictionary<string, long> Metrics, bool AwaitsKey = false, string? Chapter = null)
{
    /// <summary>The counters and marks before any limit, which only go up within one playthrough.</summary>
    public IReadOnlyDictionary<string, long>? Totals { get; init; }
}

/// <summary>Why a stored save has no reading, as the owner of the site sees it.</summary>
public static class UnreadReason
{
    public const int MaxLength = 20;
    public const string Unknown = "unknown";
    public const string Encrypted = "encrypted";
    public const string Nothing = "nothing";
    public const string Limit = "limit";
}

/// <summary>Reads one save format. The content comes from the user and is never executed.</summary>
public interface ISaveReader
{
    /// <summary>The stable identifier of the only game this reader knows, or null for a general format.</summary>
    string? GameId { get; }

    /// <returns>The reading, or null when the content is not of this format.</returns>
    SaveReading? Read(ReadOnlyMemory<byte> content);
}
