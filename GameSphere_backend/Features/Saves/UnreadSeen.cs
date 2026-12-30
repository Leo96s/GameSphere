namespace GameSphere_backend.Features.Saves;

/// <summary>The reason that the owner of the site already saw for a game.</summary>
public sealed class UnreadSeen
{
    public const int MaxGameLength = 64;

    /// <summary>The number of the catalogue, or an impression made with a secret of the server, never of the title alone.</summary>
    public required string Game { get; set; }

    public required string Reason { get; set; }
}
