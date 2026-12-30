namespace GameSphere_backend.Features.Saves.Readers;

/// <summary>Tries the readers in the order they were registered: games first, general formats last.</summary>
public sealed class SaveReaderCatalog(IEnumerable<ISaveReader> readers)
{
    private readonly IReadOnlyList<ISaveReader> _readers = readers.ToList();

    /// <summary>
    /// Increase it when a reader is added or changed. Saves read with an older revision are read
    /// again when the application starts.
    /// </summary>
    public const int Revision = 8;

    /// <summary>
    /// The revision to record. A save that waits for a key stays outdated, so that every start tries it again until
    /// the key is there.
    /// </summary>
    public static int RevisionOf(SaveReading? reading) => reading?.AwaitsKey == true ? Revision - 1 : Revision;

    /// <summary>Larger saves are stored but not read, to limit the memory and time of each upload.</summary>
    public const int MaxBytes = 8 * 1024 * 1024;

    /// <summary>The games that have their own reader.</summary>
    public IReadOnlySet<string> GameIds { get; } = readers.Select(reader => reader.GameId).OfType<string>().ToHashSet();

    /// <returns>The reading, or null when no reader knows the content.</returns>
    public SaveReading? Read(ReadOnlyMemory<byte> content) =>
        content.Length > MaxBytes ? null : _readers.Select(reader => reader.Read(content)).FirstOrDefault(reading => reading is not null);

    /// <returns>The reading, or else why there is none.</returns>
    public async Task<(SaveReading? Reading, string? Unread)> ReadWithReasonAsync(Stream content, CancellationToken cancellationToken)
    {
        if (content.Length > MaxBytes)
        {
            return (null, UnreadReason.Limit);
        }

        var bytes = new byte[content.Length];
        await content.ReadExactlyAsync(bytes, cancellationToken);
        var unread = UnreadReason.Unknown;
        foreach (var reader in _readers)
        {
            if (reader is Automatic.AutomaticReader automatic)
            {
                var (reading, reason) = automatic.ReadWithReason(bytes);
                if (reading is not null)
                {
                    return (reading, null);
                }

                unread = reason!;
            }
            else if (reader.Read(bytes) is { } reading)
            {
                return (reading, null);
            }
        }

        return (null, unread);
    }

    public async Task<SaveReading?> ReadAsync(Stream content, CancellationToken cancellationToken)
    {
        if (content.Length > MaxBytes)
        {
            return null;
        }

        var bytes = new byte[content.Length];
        await content.ReadExactlyAsync(bytes, cancellationToken);
        return Read(bytes);
    }
}
