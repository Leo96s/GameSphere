using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Sync;

/// <summary>
/// A game that the person removed from the library, as it can be known again: also without an entry on this PC, or with
/// one that only appears later.
/// </summary>
/// <param name="Titles">The one of the library and those of the stores.</param>
public sealed record RemovedGame(
    IReadOnlyList<string> Titles, int? CatalogId, IReadOnlyList<int> SteamAppIds, IReadOnlyList<HeroicGame> Heroic)
{
    // A file edited by hand can have nulls where the types say there are none.
    internal bool IsWhole() =>
        Titles is not null && Titles.All(title => title is not null) && SteamAppIds is not null
        && Heroic is not null && Heroic.All(game => game is { AppName: not null });

    /// <summary>To compare with the entries of this PC.</summary>
    internal SameGames Same()
    {
        var same = new SameGames { SteamTellsApart = true };
        same.Add(this);
        return same;
    }
}
