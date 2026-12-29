using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Sync;

/// <summary>Finds which game a new one is: the same path, the same Steam number or the same simplified title.</summary>
/// <remarks>
/// A shortcut of Steam is also the game whose folder holds its program. One for each search: the hours of what was found
/// before are replaced, and those of the same search are compared.
/// </remarks>
internal sealed class KnownGames
{
    private readonly List<LocalGame> _games = [];
    private readonly Dictionary<string, int> _byPath = new(RealPath.Comparer);
    private readonly Dictionary<int, int> _bySteam = [];
    private readonly Dictionary<string, int> _byTitle = [];
    // Only of what the person removed, which must not come back under another path and title.
    private readonly Dictionary<HeroicGame, int> _removed = [];
    private readonly HashSet<int> _found = [];
    private readonly IReadOnlyList<SameGames> _gone;
    private readonly IReadOnlySet<Guid> _busy;
    private readonly Func<string, string> _realPath;
    // Entries of shortcuts that are another game, left out at the end so that the positions do not change meanwhile.
    private readonly HashSet<int> _leaving = [];
    // What this search found in Steam, each once.
    private readonly List<FoundGame> _shortcuts = [];

    public KnownGames(
        IEnumerable<LocalGame> games, IReadOnlyList<RemovedGame> removed, IReadOnlySet<Guid> busy, Func<string, string> realPath)
    {
        _realPath = realPath;
        _busy = busy;
        _gone = [.. removed.Select(game => game.Same())];
        foreach (var game in games)
        {
            _games.Add(game);
            Index(game, _games.Count - 1);
        }
    }

    /// <summary>All that one search found. The games with a folder go first, so that the shortcuts can be found in them.</summary>
    public void Add(IReadOnlyList<FoundGame> found)
    {
        var games = new List<FoundGame>();
        foreach (var game in found)
        {
            foreach (var shortcut in game.Shortcuts)
            {
                Note(shortcut);
            }

            var own = game with { Shortcuts = [] };
            if (own.IsShortcut)
            {
                // With others of its title, it is among them too, and only there with its own time.
                if (!game.Shortcuts.Any(other => other.Shortcut!.IsSame(own.Shortcut!)))
                {
                    Note(own);
                }
            }
            else
            {
                // What the search took a shortcut for is decided again below, with what is known.
                games.Add(own with { Shortcut = null });
            }
        }

        foreach (var game in games)
        {
            Add(game);
        }

        AddShortcuts();
    }

    public IReadOnlyList<LocalGame> ToList() => [.. _games.Where((_, index) => !_leaving.Contains(index))];

    /// <summary>One of each shortcut, with the most time: two installs of Steam can have the same one.</summary>
    private void Note(FoundGame shortcut)
    {
        var index = _shortcuts.FindIndex(other => other.Shortcut!.IsSame(shortcut.Shortcut!));
        if (index < 0)
        {
            _shortcuts.Add(shortcut);
        }
        else if ((shortcut.Minutes ?? 0) > (_shortcuts[index].Minutes ?? 0))
        {
            _shortcuts[index] = shortcut;
        }
    }

    private void Add(FoundGame found)
    {
        var leaving = LeavingFor(found);
        if (Find(found, leaving) is { } index)
        {
            Set(index, _games[index].With(found, isSameSearch: _found.Contains(index)));
        }
        // A loose folder of what is already in the library as a shortcut is the same game.
        else if (found.Store != GameStore.Folder || !HoldsOneInLibrary(found.Path))
        {
            AddNew(found);
        }
    }

    private int AddNew(FoundGame found)
    {
        var index = _games.Count;
        var game = LocalGame.From(found);
        _games.Add(_gone.Any(gone => gone.Has(game)) ? game.Removed() : game);
        _found.Add(index);
        Index(_games[index], index);
        return index;
    }

    private void Set(int index, LocalGame game)
    {
        _games[index] = game;
        _found.Add(index);
        Index(game, index);
    }

    /// <summary>
    /// The entries of shortcuts inside the folder of this game, which leave for it. A title in common must not join them.
    /// </summary>
    private HashSet<int> LeavingFor(FoundGame found)
    {
        var leaving = new HashSet<int>();
        if (found.IsProgram || found.Store == GameStore.Minecraft)
        {
            return leaving;
        }

        var folder = _realPath(found.Path);
        foreach (var shortcut in _shortcuts)
        {
            if (ShortcutFolders.Holder(shortcut.Shortcut!.Program, [(found, folder)]) is not null && EntryOf(shortcut) is { } entry
                && CanLeave(entry) && _games[entry].Status != LocalGameStatus.Skipped)
            {
                leaving.Add(entry);
            }
        }

        return leaving;
    }

    /// <summary>
    /// The one place that says which entry a shortcut already is: the one with its number and its program, or with its number
    /// and its title when the program moved. An entry of an earlier version has no number, and is known by its program with
    /// the same title or, for a program of one game, when there is one entry and one shortcut of it. Never by the program
    /// alone in any other case.
    /// </summary>
    private int? EntryOf(FoundGame found)
    {
        var shortcut = found.Shortcut!;
        var known = First(game => game.Shortcut?.IsSame(shortcut) == true)
            ?? First(game => game.Shortcut?.Id == shortcut.Id && HasTitle(game, found));
        if (known is not null)
        {
            return known;
        }

        bool IsOfProgram(LocalGame game) => ProgramOf(game) is { } program && RealPath.Comparer.Equals(program, shortcut.Program);
        var named = First(game => game.Shortcut is null && IsOfProgram(game) && HasTitle(game, found));
        if (named is not null || Executables.IsShared(shortcut.Program) || Executables.IsLauncher(shortcut.Program)
            || _shortcuts.Count(other => RealPath.Comparer.Equals(other.Shortcut!.Program, shortcut.Program)) != 1)
        {
            return named;
        }

        var only = Enumerable.Range(0, _games.Count).Where(index => !_leaving.Contains(index) && IsOfProgram(_games[index])).ToList();
        return only.Count == 1 && _games[only[0]].Shortcut is null ? only[0] : null;
    }

    private int? First(Func<LocalGame, bool> isWanted)
    {
        for (var index = 0; index < _games.Count; index++)
        {
            if (!_leaving.Contains(index) && isWanted(_games[index]))
            {
                return index;
            }
        }

        return null;
    }

    /// <summary>The real program of the entry of a shortcut. Null for any other game.</summary>
    private string? ProgramOf(LocalGame game)
        => game.Shortcut?.Program ?? (IsOwn(game) ? _realPath(game.Path) : null);

    /// <summary>The entry that a shortcut has on its own, not that of a game it was joined to.</summary>
    private static bool IsOwn(LocalGame game) => game is { IsProgram: true, Store: GameStore.Steam };

    private static bool HasTitle(LocalGame game, FoundGame found)
        => GameTitle.Key(found.Title, isProgram: true) == GameTitle.Key(game.Title, game.IsProgram);

    private static bool IsRefused(LocalGame game) => game is { Status: LocalGameStatus.Skipped, IsRemoved: false };

    /// <summary>In the library, chosen by the person, or with something still to be sent.</summary>
    private bool IsKept(LocalGame game)
        => game.Status == LocalGameStatus.InLibrary || game.IsDecided || game.SaveQuestion is not null || _busy.Contains(game.Id);

    /// <summary>An entry of a shortcut that was only found, which leaves when the shortcut turns out to be of a game.</summary>
    private bool CanLeave(int index) => IsOwn(_games[index]) && !_games[index].IsRemoved && !IsKept(_games[index]);

    private void AddShortcuts()
    {
        var folders = _games.Select((game, index) => (game, index))
            .Where(found => found.game is { IsProgram: false, Store: not GameStore.Minecraft })
            .Select(found => (Game: new Position(found.index), Folder: _realPath(found.game.Path)))
            .ToList();
        var held = _shortcuts
            .Select(shortcut => (Shortcut: shortcut, Holder: ShortcutFolders.Holder(shortcut.Shortcut!.Program, folders)?.Index))
            .ToList();
        // The games that already have a shortcut of this search.
        var taken = new HashSet<int>();
        var rest = new List<FoundGame>();
        foreach (var group in held.GroupBy(found => found.Holder))
        {
            var inside = group.Select(found => found.Shortcut).ToList();
            if (group.Key is not { } index || IsRefused(_games[index]))
            {
                rest.AddRange(inside);
                continue;
            }

            // The one that the game already is stays. Otherwise there has to be only one.
            var game = _games[index];
            var chosen = inside.Find(found => game.Shortcut?.IsSame(found.Shortcut!) == true)
                ?? inside.Find(found => game.Shortcut?.Id == found.Shortcut!.Id && HasTitle(game, found))
                ?? (inside.Count == 1 ? inside[0] : null);
            foreach (var shortcut in inside)
            {
                var entry = EntryOf(shortcut);
                // An entry that counts keeps its shortcut. One that the person removed does not.
                var isElsewhere = entry is { } other && other != index && IsOwn(_games[other]) && !_games[other].IsRemoved
                    && IsKept(_games[other]);
                if (ReferenceEquals(shortcut, chosen) && !isElsewhere)
                {
                    Give(index, shortcut, entry, taken);
                }
                else
                {
                    rest.Add(shortcut);
                }
            }
        }

        // First those that already are a game, so that no title takes their place.
        var others = new List<FoundGame>();
        foreach (var shortcut in rest)
        {
            if (EntryOf(shortcut) is not { } entry || taken.Contains(entry))
            {
                others.Add(shortcut);
            }
            else if (IsOwn(_games[entry]))
            {
                if (_games[entry].IsRemoved || IsKept(_games[entry]))
                {
                    Update(entry, shortcut, taken);
                }
                else
                {
                    others.Add(shortcut);
                }
            }
            // A game that it was joined to keeps it, also after it is renamed in Steam.
            else if (_games[entry].Shortcut is not null)
            {
                Give(entry, shortcut, entry, taken);
            }
            else
            {
                others.Add(shortcut);
            }
        }

        foreach (var shortcut in others)
        {
            Place(shortcut, taken);
        }
    }

    /// <summary>A shortcut that neither a folder nor what is already known claimed. None is left out.</summary>
    private void Place(FoundGame shortcut, HashSet<int> taken)
    {
        var entry = EntryOf(shortcut) is { } known && !taken.Contains(known) ? known : (int?)null;
        var title = GameTitle.Key(shortcut.Title, isProgram: true);
        // Another shortcut of this search stays where it is.
        bool IsNamed(int index) => !taken.Contains(index) && !_leaving.Contains(index)
            && (_games[index].Shortcut is not { } current || current.IsSame(shortcut.Shortcut!)
                || !_shortcuts.Exists(other => other.Shortcut!.IsSame(current)))
            && GameTitle.Key(_games[index].Title, _games[index].IsProgram) == title;
        var named = Enumerable.Range(0, _games.Count).Where(IsNamed).Select(index => (int?)index).ToList();

        // A game with this title gains it, and never its program instead of the folder. Not a folder that was refused.
        if (named.Find(index => !_games[index!.Value].IsProgram && !IsRefused(_games[index.Value])) is { } titled)
        {
            Give(titled, shortcut, entry, taken);
        }
        else if ((entry ?? named.FirstOrDefault()) is { } index)
        {
            Update(index, shortcut, taken);
        }
        else
        {
            var added = AddNew(shortcut);
            taken.Add(added);
            TakeFromOthers(added, shortcut.Shortcut!.Id);
        }
    }

    /// <summary>The entry of a shortcut takes what the search knows of it.</summary>
    private void Update(int index, FoundGame shortcut, HashSet<int> taken)
    {
        taken.Add(index);
        Set(index, _games[index].With(shortcut, isSameSearch: _found.Contains(index)));
        TakeFromOthers(index, shortcut.Shortcut!.Id);
    }

    /// <summary>The game only gains the shortcut, and the entry that the shortcut had on its own leaves.</summary>
    private void Give(int index, FoundGame shortcut, int? entry, HashSet<int> taken)
    {
        if (entry is { } own && own != index && CanLeave(own))
        {
            _leaving.Add(own);
        }

        taken.Add(index);
        _games[index] = _games[index] with { Shortcut = shortcut.Shortcut };
        TakeFromOthers(index, shortcut.Shortcut!.Id);
    }

    /// <summary>A number of Steam is of one game at most.</summary>
    private void TakeFromOthers(int index, uint id)
    {
        for (var other = 0; other < _games.Count; other++)
        {
            if (other != index && _games[other].Shortcut?.Id == id)
            {
                _games[other] = _games[other] with { Shortcut = null };
            }
        }
    }

    private bool HoldsOneInLibrary(string folder)
    {
        var real = _realPath(folder);
        return _games.Any(game => game.Status == LocalGameStatus.InLibrary && ProgramOf(game) is { } program
            && !Executables.IsShared(program) && !Executables.IsLauncher(program)
            && ShortcutFolders.Holds(real, program));
    }

    private int? Find(FoundGame found, HashSet<int> leaving)
    {
        var index = 0;
        if ((!found.IsProgram && _byPath.TryGetValue(PathKey(found.Path), out index))
            || (found.SteamAppId is { } appId && _bySteam.TryGetValue(appId, out index))
            || (found.Heroic is { } heroic && _removed.TryGetValue(heroic, out index)))
        {
            return index;
        }

        if (GameTitle.Key(found.Title, found.IsProgram) is not { } title || !_byTitle.TryGetValue(title, out index))
        {
            return null;
        }

        if (!leaving.Contains(index))
        {
            return index;
        }

        var other = _games.FindIndex(game => GameTitle.Key(game.Title, game.IsProgram) == title);
        while (other >= 0 && leaving.Contains(other))
        {
            other = _games.FindIndex(other + 1, game => GameTitle.Key(game.Title, game.IsProgram) == title);
        }

        return other < 0 ? null : other;
    }

    private void Index(LocalGame game, int index)
    {
        if (!game.IsProgram)
        {
            _byPath.TryAdd(PathKey(game.Path), index);
        }

        if (game is { IsRemoved: true, Heroic: { } heroic })
        {
            _removed.TryAdd(heroic, index);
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

    private sealed record Position(int Index);
}
