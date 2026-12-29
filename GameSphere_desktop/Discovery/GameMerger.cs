namespace GameSphere_desktop.Discovery;

/// <summary>Counts a game once when several sources, or several folders, lead to it.</summary>
internal sealed class GameMerger(IErrorLog log)
{
    private readonly List<Group> _groups = [];
    private readonly List<FoundGame> _shortcuts = [];
    private readonly Dictionary<string, Group> _byKey = new(RealPath.Comparer);

    public IReadOnlyList<FoundGame> Games
    {
        get
        {
            var games = _groups.Select(group => (Game: group.Merge(), group.Path, Group: group)).ToList();
            var stores = games.Where(found => found.Game.Store != GameStore.Folder && found.Path is not null)
                .Select(found => found.Path!)
                .ToList();
            // A game of a store is never repeated as a loose one, even when the folder found is above it or inside it.
            var shown = games
                .Where(found => found.Game.Store != GameStore.Folder || found.Path is not { } path
                    || !stores.Exists(store => RealPath.IsInside(store, path) || RealPath.IsInside(path, store)))
                .ToList();
            var (attached, alone) = PlaceShortcuts(shown.Select(found => (found.Group, found.Game, found.Path)).ToList());
            return
            [
                .. shown.Select(found => attached.TryGetValue(found.Group, out var shortcuts)
                    // A program keeps none, or it would be taken for a shortcut itself.
                    ? found.Game with { Shortcut = found.Game.IsProgram ? null : shortcuts[0].Shortcut, Shortcuts = shortcuts }
                    : found.Game),
                .. alone,
            ];
        }
    }

    /// <summary>
    /// Says which game each shortcut is: the one whose folder holds its program, or else the one with its title. The ones of
    /// no game are counted among themselves.
    /// </summary>
    private (Dictionary<Group, List<FoundGame>> Attached, List<FoundGame> Alone) PlaceShortcuts(
        IReadOnlyList<(Group Group, FoundGame Game, string? Path)> games)
    {
        var folders = games.Where(found => found.Path is not null && found.Game.Store != GameStore.Minecraft)
            .Select(found => (found.Group, found.Path!))
            .ToList();
        var held = _shortcuts.Select(shortcut => (Shortcut: shortcut, Holder: ShortcutFolders.Holder(shortcut.Shortcut!.Program, folders)))
            .ToList();
        // With two different shortcuts in one folder, nobody knows which one is the game.
        var certain = held.Where(found => found.Holder is not null)
            .GroupBy(found => found.Holder!)
            .Where(group => group.All(found => found.Shortcut.Shortcut!.IsSame(group.First().Shortcut.Shortcut!)))
            .Select(group => group.Key)
            .ToHashSet();

        var attached = new Dictionary<Group, List<FoundGame>>();
        var alone = new List<List<FoundGame>>();
        var byTitle = new Dictionary<string, List<FoundGame>>();
        var visible = games.Select(found => found.Group).ToHashSet();
        foreach (var (shortcut, holder) in held)
        {
            var key = GameTitle.Key(shortcut.Title, isProgram: true)!;
            var target = holder is not null && certain.Contains(holder)
                ? holder
                : _byKey.GetValueOrDefault("title:" + key) is { } titled && visible.Contains(titled) ? titled : null;
            if (target is not null)
            {
                if (!attached.TryGetValue(target, out var list))
                {
                    attached[target] = list = [];
                }

                list.Add(shortcut);
            }
            else if (byTitle.TryGetValue(key, out var same))
            {
                same.Add(shortcut);
            }
            else
            {
                byTitle[key] = same = [shortcut];
                alone.Add(same);
            }
        }

        return (attached, [.. alone.Select(same => same[0] with
        {
            Minutes = same.Max(game => game.Minutes),
            // All of them when there are several, each with its own time.
            Shortcuts = same.Count() > 1 ? [.. same] : [],
        })]);
    }

    public void Add(FoundGame game)
    {
        // Kept apart until every folder is known, so that the order of the sources does not count.
        if (game.IsShortcut)
        {
            if (_shortcuts.Count < GameFinder.MaxGames)
            {
                _shortcuts.Add(game);
            }

            return;
        }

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
            target.Path ??= other.Path;
            target.Keys.AddRange(other.Keys);
            _groups.Remove(other);
        }

        target.Games.Add(game);
        target.Keys.AddRange(keys);
        // That of the store, when the group has one.
        if (!game.IsProgram && (game.Store != GameStore.Folder || target.Path is null))
        {
            target.Path = RealPathOrOwn(game.Path);
        }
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

        public string? Path { get; set; }

        public FoundGame Merge() => (Games.Find(game => game.SteamAppId is not null)
            ?? Games.Find(game => game.Store != GameStore.Folder) ?? Games[0]) with
        {
            Minutes = Games.Max(game => game.Minutes),
            NeedsConfirmation = Games.TrueForAll(game => game.NeedsConfirmation),
            // Also when another source wins. The Epic one comes first, because Epic knows its hours.
            Heroic = Games.Select(game => game.Heroic).OfType<HeroicGame>().MinBy(heroic => heroic.Runner),
        };
    }
}
