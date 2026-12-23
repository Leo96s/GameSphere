using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Sync;

/// <summary>Finds which game a new one is: the same path, the same Steam number or the same simplified title.</summary>
/// <remarks>One for each search: the hours of what was found before are replaced, and those of the same search are compared.</remarks>
internal sealed class KnownGames
{
    private readonly List<LocalGame> _games = [];
    private readonly Dictionary<string, int> _byPath = new(RealPath.Comparer);
    private readonly Dictionary<int, int> _bySteam = [];
    private readonly Dictionary<string, int> _byTitle = [];
    private readonly HashSet<int> _found = [];

    public KnownGames(IEnumerable<LocalGame> games)
    {
        foreach (var game in games)
        {
            _games.Add(game);
            Index(game, _games.Count - 1);
        }
    }

    public void Add(FoundGame found)
    {
        if (Find(found) is { } index)
        {
            _games[index] = _games[index].With(found, isSameSearch: _found.Contains(index));
        }
        else
        {
            index = _games.Count;
            _games.Add(LocalGame.From(found));
        }

        _found.Add(index);
        Index(_games[index], index);
    }

    public IReadOnlyList<LocalGame> ToList() => [.. _games];

    private int? Find(FoundGame found)
    {
        var index = 0;
        return (!found.IsProgram && _byPath.TryGetValue(PathKey(found.Path), out index))
            || (found.SteamAppId is { } appId && _bySteam.TryGetValue(appId, out index))
            || (GameTitle.Key(found.Title, found.IsProgram) is { } title && _byTitle.TryGetValue(title, out index))
                ? index
                : null;
    }

    private void Index(LocalGame game, int index)
    {
        if (!game.IsProgram)
        {
            _byPath.TryAdd(PathKey(game.Path), index);
        }

        if (game.SteamAppId is { } appId)
        {
            _bySteam.TryAdd(appId, index);
        }

        // Two titles made only of symbols are not the same game.
        if (GameTitle.Key(game.Title, game.IsProgram) is { } title)
        {
            _byTitle.TryAdd(title, index);
        }
    }

    private static string PathKey(string path) => Path.TrimEndingDirectorySeparator(path);
}
