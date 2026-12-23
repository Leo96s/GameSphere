namespace GameSphere_desktop.Discovery;

/// <summary>Counts a game once when several sources, or several folders, lead to it.</summary>
internal sealed class GameMerger(IErrorLog log)
{
    private readonly List<Group> _groups = [];
    private readonly Dictionary<string, Group> _byKey = new(RealPath.Comparer);

    public IReadOnlyList<FoundGame> Games => [.. _groups.Select(group => group.Merge())];

    public void Add(FoundGame game)
    {
        var keys = Keys(game).ToList();
        var matches = keys.Select(key => _byKey.GetValueOrDefault(key)).OfType<Group>().Distinct().ToList();
        if (matches.Count == 0 && _groups.Count == GameFinder.MaxGames)
        {
            return;
        }

        // One game can show that two others, so far apart, are the same.
        var target = matches.MinBy(_groups.IndexOf);
        if (target is null)
        {
            target = new Group();
            _groups.Add(target);
        }

        foreach (var other in matches.Where(match => match != target).OrderBy(_groups.IndexOf).ToList())
        {
            target.Games.AddRange(other.Games);
            target.Keys.AddRange(other.Keys);
            _groups.Remove(other);
        }

        target.Games.Add(game);
        target.Keys.AddRange(keys);
        foreach (var key in target.Keys)
        {
            _byKey[key] = target;
        }
    }

    private IEnumerable<string> Keys(FoundGame game)
    {
        if (!game.IsProgram)
        {
            yield return "path:" + RealPathOrOwn(game.Path);
        }

        if (game.SteamAppId is { } id)
        {
            yield return "steam:" + id;
        }

        if (GameTitle.Key(game.Title, game.IsProgram) is { } title)
        {
            yield return "title:" + title;
        }
    }

    private string RealPathOrOwn(string path)
    {
        try
        {
            return RealPath.Of(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            log.Write("Discovery path", error);
            return path;
        }
    }

    private sealed class Group
    {
        public List<FoundGame> Games { get; } = [];

        public List<string> Keys { get; } = [];

        public FoundGame Merge() => (Games.Find(game => game.SteamAppId is not null) ?? Games[0]) with
        {
            Minutes = Games.Max(game => game.Minutes),
            NeedsConfirmation = Games.TrueForAll(game => game.NeedsConfirmation),
        };
    }
}
