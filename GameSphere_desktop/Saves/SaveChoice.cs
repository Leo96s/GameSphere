namespace GameSphere_desktop.Saves;

public enum SaveChoiceKind
{
    File,
    /// <summary>The game keeps no saves in this PC.</summary>
    None,
}

/// <summary>What the person, or a clear case, decided about the save of a game.</summary>
/// <param name="Path">The real path of the file. Null with <see cref="SaveChoiceKind.None"/>.</param>
public sealed record SaveChoice(SaveChoiceKind Kind, string? Path);

public sealed record SaveCandidate(string Path, long Bytes, DateTimeOffset ChangedAt, bool HasSign)
{
    /// <summary>It could not be read when the game closed, so only the person can tell.</summary>
    public bool IsUnreadable { get; init; }
}
