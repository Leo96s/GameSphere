namespace GameSphere_desktop.Discovery;

/// <summary>What every store has in common: one place at a time, and a failure only costs the entry it is in.</summary>
public abstract class GameSource(IErrorLog log) : IGameSource
{
    private readonly HashSet<string> _leftOut = [];

    public IReadOnlyList<string> LeftOut => [.. _leftOut.Order(StringComparer.OrdinalIgnoreCase)];

    private protected IErrorLog Log { get; } = log;

    public IEnumerable<FoundGame> Find(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken)
    {
        _leftOut.Clear();
        return [.. places.SelectMany(place => SearchPlace(place, places, cancellationToken))];
    }

    public IEnumerable<FoundGame> FindIn(SearchPlace place, IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken)
    {
        _leftOut.Clear();
        return SearchPlace(place, places, cancellationToken);
    }

    private protected abstract IEnumerable<FoundGame?> Search(SearchScope scope);

    private protected void LeaveOut(string title)
    {
        if (_leftOut.Count < GameFinder.MaxGames)
        {
            _leftOut.Add(title);
        }
    }

    /// <summary>Null when the title has nothing to show.</summary>
    private protected static FoundGame? Game(
        string? title, GameStore store, string path, int? steamAppId = null, int? minutes = null, bool needsConfirmation = false,
        bool isProgram = false)
        => GameTitle.Clean(title) is { } clean ? new FoundGame(clean, store, path, steamAppId, minutes, needsConfirmation, isProgram) : null;

    /// <summary>Runs one step. If it fails, the kind of error is noted and the search goes on without it.</summary>
    private protected T? Attempt<T>(string what, SearchScope scope, Func<T?> step)
    {
        scope.CancellationToken.ThrowIfCancellationRequested();
        try
        {
            return step();
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // Only what was being read, never the full path: it has the person's name in it.
            Log.Write($"Discovery {GetType().Name} {what}", error);
            return default;
        }
    }

    private List<FoundGame> SearchPlace(SearchPlace place, IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var games = new List<FoundGame>();
        if (DiskFolder.Open(place.Root, Log) is { } root)
        {
            var scope = new SearchScope(place, root, places, Log, cancellationToken);
            Attempt("place", scope, () =>
            {
                games.AddRange(Search(scope).OfType<FoundGame>().Take(GameFinder.MaxGames));
                return games;
            });
        }

        return games;
    }
}
