namespace GameSphere_desktop.Discovery;

public enum PlaceKind
{
    /// <summary>The person's own folder.</summary>
    Home,

    /// <summary>The drive Windows is installed in.</summary>
    System,

    /// <summary>Any other disk.</summary>
    Disk,

    /// <summary>A folder the person chose.</summary>
    Folder,
}

public sealed record SearchPlace(string Root, PlaceKind Kind);

public interface IPlaces
{
    IReadOnlyList<SearchPlace> Current();
}

/// <param name="Games">What was found in this place.</param>
/// <param name="All">What was found in every place so far, each game once.</param>
public sealed record SearchProgress(SearchPlace Place, bool Done, IReadOnlyList<FoundGame> Games, IReadOnlyList<FoundGame> All);

public sealed record SearchResult(IReadOnlyList<FoundGame> Games, IReadOnlyList<string> LeftOut);

public interface IGameSource
{
    /// <summary>Names the last search recognised as programs instead of games.</summary>
    IReadOnlyList<string> LeftOut => [];

    IEnumerable<FoundGame> Find(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken);

    /// <summary>
    /// Searches one place. The others are only there to follow what a store's files say about other disks.
    /// </summary>
    IEnumerable<FoundGame> FindIn(SearchPlace place, IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken)
        => Find([place], cancellationToken);
}
