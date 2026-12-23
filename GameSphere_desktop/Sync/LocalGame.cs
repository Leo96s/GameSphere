using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Sync;

public enum LocalGameStatus
{
    /// <summary>Still to be sent.</summary>
    Waiting,
    InLibrary,
    ToConfirm,
    /// <summary>The person does not want it in the library.</summary>
    Skipped,
}

/// <summary>A game found in this PC and what was decided about it.</summary>
public sealed record LocalGame(
    Guid Id, string Title, GameStore Store, string Path, int? SteamAppId, int? Minutes, bool NeedsConfirmation, LocalGameStatus Status)
{
    /// <summary>As in <see cref="FoundGame.IsProgram"/>.</summary>
    public bool IsProgram { get; init; }

    /// <summary>The game of the library. Null while it is not there.</summary>
    public int? GameId { get; init; }

    /// <summary>If this app added it. Null while it is not in the library.</summary>
    public bool? IsNew { get; init; }

    public string? CoverUrl { get; init; }

    /// <summary>What it can be, the best one first.</summary>
    public IReadOnlyList<CatalogMatch> Candidates { get; init; } = [];

    /// <summary>The person already chose, so it is sent without asking again.</summary>
    public bool IsDecided { get; init; }

    /// <summary>The candidate that the person chose. Null with <see cref="IsDecided"/> means only the name.</summary>
    public int? CatalogId { get; init; }

    internal static LocalGame From(FoundGame found) => new(
        Guid.NewGuid(), found.Title, found.Store, found.Path, found.SteamAppId, found.Minutes, found.NeedsConfirmation,
        LocalGameStatus.Waiting)
    {
        IsProgram = found.IsProgram,
    };

    /// <summary>Adds what a new search knows, without losing what was decided.</summary>
    /// <param name="found">What was found.</param>
    /// <param name="isSameSearch">This search already found the game once, so the most hours stay.</param>
    internal LocalGame With(FoundGame found, bool isSameSearch)
    {
        var isBetter = SteamAppId is null && found.SteamAppId is not null;
        var isClearer = isBetter || (NeedsConfirmation && !found.NeedsConfirmation);
        // In the same store, another path means that the game was moved.
        var isMoved = isBetter || Store == found.Store;
        var game = isBetter ? this with { Title = found.Title, Store = found.Store, SteamAppId = found.SteamAppId } : this;
        return game with
        {
            Path = isMoved ? found.Path : Path,
            IsProgram = isMoved ? found.IsProgram : IsProgram,
            // Not the most ever seen, which could be of another Steam account.
            Minutes = isSameSearch && !(Minutes is null || found.Minutes > Minutes) ? Minutes : found.Minutes,
            NeedsConfirmation = NeedsConfirmation && found.NeedsConfirmation,
            // What nobody could recognise before may be recognised now.
            Status = Status == LocalGameStatus.ToConfirm && isClearer ? LocalGameStatus.Waiting : Status,
        };
    }
}
