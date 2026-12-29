namespace GameSphere_desktop.Discovery;

/// <summary>Asks every source about every place, and gives each game back once.</summary>
public sealed class GameFinder(IReadOnlyList<IGameSource> sources, IErrorLog log)
{
    internal const int MaxGames = 2000;

    // Sources keep what they left out until the next search, so two searches cannot share them.
    private readonly SemaphoreSlim _oneAtATime = new(1, 1);

    public static GameFinder CreateDefault(IErrorLog log)
    {
        var registry = StoreRegistry.ForThisPc(log);
        return new GameFinder(
        [
            // First, so that it is what counts when a store has a game with the same name.
            new MinecraftSource(MinecraftFolders.ForThisPc(log)),
            new SteamSource(log),
            new EpicSource(log),
            new HeroicSource(log),
            new GogSource(log, registry),
            new XboxSource(log),
            new EaSource(log),
            new UbisoftSource(log, registry),
            new RockstarSource(log, registry),
            new RiotSource(log),
            new FolderSource(log),
            new LooseGameSource(log, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
        ], log);
    }

    public async Task<SearchResult> FindAsync(
        IReadOnlyList<SearchPlace> places, IProgress<SearchProgress>? progress, CancellationToken cancellationToken)
    {
        await _oneAtATime.WaitAsync(cancellationToken);
        try
        {
            return await Task.Run(() => Search(places, progress, cancellationToken), cancellationToken);
        }
        finally
        {
            _oneAtATime.Release();
        }
    }

    private SearchResult Search(IReadOnlyList<SearchPlace> places, IProgress<SearchProgress>? progress, CancellationToken cancellationToken)
    {
        var all = new GameMerger(log);
        var leftOut = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var place in places)
        {
            progress?.Report(new SearchProgress(place, Done: false, [], all.Games));
            var here = new GameMerger(log);
            foreach (var source in sources)
            {
                foreach (var game in SearchSource(source, place, places, leftOut, cancellationToken))
                {
                    Add(game, all, here);
                }
            }

            progress?.Report(new SearchProgress(place, Done: true, here.Games, all.Games));
        }

        return new SearchResult(all.Games, [.. leftOut]);
    }

    private void Add(FoundGame game, GameMerger all, GameMerger here)
    {
        try
        {
            all.Add(game);
            here.Add(game);
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            log.Write("Discovery merge", error);
        }
    }

    private List<FoundGame> SearchSource(
        IGameSource source, SearchPlace place, IReadOnlyList<SearchPlace> places, SortedSet<string> leftOut, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var games = new List<FoundGame>();
        try
        {
            foreach (var game in source.FindIn(place, places, cancellationToken).Take(MaxGames))
            {
                if (GameTitle.Clean(game.Title) is { } title)
                {
                    games.Add(game with { Title = title });
                }
            }

            leftOut.UnionWith(source.LeftOut);
        }
        catch (Exception error) when (!cancellationToken.IsCancellationRequested)
        {
            log.Write("Discovery " + source.GetType().Name, error);
        }

        return games;
    }
}
