namespace GameSphere_desktop.Sync;

/// <summary>
/// What the screens show of the account: first what was kept in this PC, then what the site says. Used in the thread of
/// the window, where <see cref="Changed"/> runs.
/// </summary>
public sealed class LibraryReader
{
    private const string GameNotFound = "game_not_found";
    private static readonly TimeSpan Recent = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(15);
    private readonly Func<ILibrarySite> _site;
    private readonly LibraryCache _cache;
    private readonly Func<string, CancellationToken, Task<string?>> _publicCover;
    private readonly TimeProvider _clock;
    private readonly IErrorLog _log;
    private readonly Action<CancellationToken> _lost;
    private readonly Func<IReadOnlyList<int>> _addedHere;
    private readonly Action<Action> _onUi;
    private readonly RetryDelay _delay = new();
    private readonly SingleFlight _reading;
    private readonly SingleFlight _opening;
    private CancellationToken _link = new(canceled: true);
    private CancellationTokenSource? _retry;
    private LibrarySnapshot? _library;
    private GameSnapshot? _game;
    private int? _opened;
    private bool _isMissing;
    private int _libraryReads;
    // What the app changed in the site. A reading that started before would put the old values back.
    private int _changes;

    internal LibraryReader(
        Func<ILibrarySite> site, LibraryCache cache, Func<string, CancellationToken, Task<string?>> publicCover, TimeProvider clock,
        IErrorLog log, Action<CancellationToken> lost, Func<IReadOnlyList<int>> addedHere, Action<Action> onUi)
    {
        _addedHere = addedHere;
        (_site, _cache, _publicCover, _clock, _log, _lost, _onUi) = (site, cache, publicCover, clock, log, lost, onUi);
        _reading = new SingleFlight(Notify);
        _opening = new SingleFlight(Notify);
    }

    /// <summary>While true, a reading that fails has no time of its own to try again.</summary>
    internal Func<bool> IsWaking { get; init; } = () => false;

    /// <summary>The changes of the person that the site does not have yet.</summary>
    internal Func<IReadOnlyList<PendingChange>> Waiting { get; init; } = () => [];

    // Made again only when what was read, or what waits, is other.
    // A class, so that a thread never sees half of it.
    private sealed record Laid<T>(T Read, IReadOnlyList<PendingChange> Waiting, T Shown);

    private Laid<LibrarySnapshot>? _shownLibrary;
    private Laid<GameSnapshot>? _shownGame;

    /// <summary>Anything below changed.</summary>
    public event Action? Changed;

    /// <summary>Null while there is nothing to show. <see cref="LibrarySnapshot.ReadAt"/> says how old it is.</summary>
    public LibrarySnapshot? Library
    {
        get
        {
            if (_library is not { } read)
            {
                return null;
            }

            var waiting = Waiting();
            var made = _shownLibrary;
            if (made is null || !ReferenceEquals(made.Read, read) || !ReferenceEquals(made.Waiting, waiting))
            {
                var isSame = !waiting.Any(change => !change.IsHeld);
                _shownLibrary = made = new(read, waiting,
                    isSame ? read : read with { Games = [.. read.Games.Select(game => With(game, waiting))] });
            }

            return made.Shown;
        }
    }

    /// <summary>The games as the site said them, without what waits.</summary>
    internal IReadOnlyList<SiteGame>? ListedBySite => _library?.Games;

    /// <summary>The page of the game given to <see cref="OpenAsync"/>, or null while there is nothing to show.</summary>
    public GameSnapshot? Game
    {
        get
        {
            if (_game is not { } read)
            {
                return null;
            }

            var waiting = Waiting();
            var made = _shownGame;
            if (made is null || !ReferenceEquals(made.Read, read) || !ReferenceEquals(made.Waiting, waiting))
            {
                var game = With(read.Game, waiting);
                _shownGame = made = new(read, waiting, ReferenceEquals(game, read.Game) ? read : read with { Game = game });
            }

            return made.Shown;
        }
    }

    // Laid over what was read, never written into what is kept of the site.
    private static SiteGame With(SiteGame game, IReadOnlyList<PendingChange> waiting) =>
        waiting.Where(change => !change.IsHeld && change.GameId == game.Id)
            .Aggregate(game, (shown, change) => change.On(shown));

    /// <summary>What waits is other, so what is shown is too.</summary>
    internal void Redraw() => Notify();

    /// <summary>
    /// The games that this PC had added and that the last reading of the site no longer has. Empty until one succeeds.
    /// </summary>
    public IReadOnlySet<int> Gone { get; private set; } = new HashSet<int>();

    /// <summary>Grows with each answer of the site, so that what failed before can be asked for again.</summary>
    public int Reads { get; private set; }

    public bool IsReading => _reading.IsRunning;

    public bool IsReadingGame => _opening.IsRunning;

    /// <summary>Why <see cref="Library"/> is not from now.</summary>
    public ApiFailure? Failure { get; private set; }

    /// <summary>Why <see cref="Game"/> is not from now.</summary>
    public ApiFailure? GameFailure { get; private set; }

    /// <summary>
    /// Reads the library again, with a reading that starts after this call. While one runs, it ends and then reads once more.
    /// </summary>
    public Task RefreshAsync()
    {
        if (_link.IsCancellationRequested)
        {
            return Task.CompletedTask;
        }

        _retry?.Cancel();
        _retry = null;
        // Nothing when none is running.
        _reading.Again();
        var reading = _reading.RunAsync(ReadLibraryAsync);
        Notify();
        return reading;
    }

    /// <returns>True when the library was read from the site after this call.</returns>
    internal async Task<bool> ReadNowAsync()
    {
        var before = _libraryReads;
        await RefreshAsync();
        return _libraryReads > before && Failure is null;
    }

    /// <summary>Shows the page of a game: the one kept in this PC, if it was already opened, and then that of the site.</summary>
    public Task OpenAsync(int gameId)
    {
        if (_opened != gameId)
        {
            (_opened, _game, GameFailure, _isMissing) = (gameId, null, null, false);
            _opening.Again();
        }

        var opening = _opening.RunAsync(ReadGameAsync);
        Notify();
        return opening;
    }

    public void Close()
    {
        (_opened, _game, GameFailure) = (null, null, null);
        Notify();
    }

    /// <summary>Shows at once what the site answered to a change, which has no progress: the one of before stays.</summary>
    internal void Apply(SiteGame answer)
    {
        _changes++;
        if (_library is { } library)
        {
            _library = library with
            {
                Games =
                [
                    .. library.Games.Select(game => game.Id == answer.Id
                        ? answer with { Progress = game.Progress, RocketLeague = game.RocketLeague }
                        : game),
                ],
            };
        }

        if (_game is { } open && open.Game.Id == answer.Id)
        {
            _game = open with { Game = answer with { Progress = open.Game.Progress, RocketLeague = open.Game.RocketLeague } };
        }

        Notify();
    }

    /// <summary>The site added a game, which shows at once.</summary>
    internal void Add(SiteGame added)
    {
        _changes++;
        if (_library is { } library && library.Games.All(game => game.Id != added.Id))
        {
            _library = library with { Games = [.. library.Games, added] };
        }

        Notify();
    }

    /// <summary>The site removed the game.</summary>
    internal void Remove(int gameId)
    {
        _changes++;
        if (_opened == gameId)
        {
            (_opened, _game, GameFailure) = (null, null, null);
        }

        if (_library is { } library)
        {
            _library = library with
            {
                Games = [.. library.Games.Where(game => game.Id != gameId)],
                Recent = library.Recent?.Where(found => found.GameId != gameId).ToList(),
            };
        }

        Notify();
    }

    /// <summary>The site deleted a version of a save.</summary>
    internal void RemoveSave(int gameId, int saveId)
    {
        _changes++;
        if (_game is { } open && open.Game.Id == gameId)
        {
            _game = open with { Saves = [.. open.Saves.Where(save => save.Id != saveId)] };
        }

        Notify();
    }

    /// <summary>The file of the cover of a game, or null when there is none.</summary>
    public async Task<string?> CoverAsync(SiteGame game)
    {
        var link = _link;
        try
        {
            if (SiteDataRules.OwnCoverKey(game.CoverUrl) is not { } key)
            {
                return game.CoverUrl is null ? null : await Task.Run(() => _publicCover(game.CoverUrl, link));
            }

            var generation = _cache.Generation;
            if (_cache.CoverPath(key) is { } kept)
            {
                return kept;
            }

            if (link.IsCancellationRequested)
            {
                return null;
            }

            var image = await Task.Run(() => _site().OwnCoverAsync(game.CoverUrl!, link), link);
            return await Task.Run(() => _cache.SaveCover(key, image, generation));
        }
        catch (ApiException exception) when (exception.Kind == ApiFailure.Unauthorized && !link.IsCancellationRequested)
        {
            _log.Write("LibraryReader.Cover", exception);
            _lost(link);
            return null;
        }
        catch (Exception exception)
        {
            // A cover that fails is only missing.
            _log.Write("LibraryReader.Cover", exception);
            return null;
        }
    }

    internal void Activate(CancellationToken link)
    {
        _link = link;
        _delay.Reset();
    }

    /// <summary>The site accepted something, or the connection is back.</summary>
    internal void Invalidate()
    {
        if (_reading.IsRunning)
        {
            _reading.Again();
        }
        else
        {
            _ = RefreshAsync();
        }
    }

    /// <summary>Reads again when the last answer is not from now. After a failure there is already a time to try again.</summary>
    internal void RefreshIfOld()
    {
        if (Library is { } library && Failure is null && !IsReading && _clock.GetUtcNow() - library.ReadAt >= Recent)
        {
            _ = RefreshAsync();
        }
    }

    /// <summary>Forgets the account, here and in the disk.</summary>
    /// <returns>False when something could not be deleted.</returns>
    internal bool Clear()
    {
        _retry?.Cancel();
        _retry = null;
        _reading.Drop();
        _opening.Drop();
        (_library, _game, Failure, GameFailure, _opened) = (null, null, null, null, null);
        Gone = new HashSet<int>();
        var isGone = _cache.Clear();
        Notify();
        return isGone;
    }

    private bool IsStale(CancellationToken link, int generation) => link.IsCancellationRequested || generation != _cache.Generation;

    private async Task ReadLibraryAsync()
    {
        var link = _link;
        var generation = _cache.Generation;
        // Those added while the site answers may not be in the answer, and say nothing of having left.
        var addedBefore = _addedHere();
        var changes = _changes;
        try
        {
            if (Library is null)
            {
                var kept = await Task.Run(_cache.Load);
                if (IsStale(link, generation))
                {
                    return;
                }

                _library = kept;
                Notify();
            }

            var site = _site();
            var recent = _library?.Recent;
            var read = await Task.Run(() => ReadAllAsync(site, recent, link), link);
            if (changes != _changes)
            {
                // Read again, because something was changed meanwhile.
                _reading.Again();
                return;
            }

            await Task.Run(() => _cache.Save(read, generation));
            if (IsStale(link, generation) || changes != _changes)
            {
                return;
            }

            var listed = read.Games.Select(game => game.Id).ToHashSet();
            Gone = addedBefore.Where(id => !listed.Contains(id)).ToHashSet();
            Reads++;
            _libraryReads++;
            (_library, Failure) = (read, null);
            _delay.Reset();
            // Now, and not only when the run ends: it can still go round once more.
            Notify();
            if (_opened is { } game)
            {
                _opening.Again();
                _ = OpenAsync(game);
            }
        }
        catch (ApiException exception) when (!IsStale(link, generation))
        {
            _log.Write("LibraryReader.Library", exception);
            Failure = exception.Kind;
            if (exception.Kind == ApiFailure.Unauthorized)
            {
                _lost(link);
            }
            else if (exception.Kind is ApiFailure.Offline or ApiFailure.Limited or ApiFailure.Server && !IsWaking())
            {
                var wait = _delay.Next();
                var asked = exception.RetryAfter > wait ? exception.RetryAfter.Value : wait;
                _ = RetryAsync(asked < LongestWait ? asked : LongestWait, link);
            }
        }
        catch (Exception exception)
        {
            // Nothing of the account that is gone, and nothing here stops the app.
            _log.Write("LibraryReader.Library", exception);
        }
    }

    private async Task<LibrarySnapshot> ReadAllAsync(
        ILibrarySite site, IReadOnlyList<SiteRecentAchievement>? recent, CancellationToken link)
    {
        var account = (await site.CheckAsync(link)).Account;
        // By id, because a game added meanwhile moves the others from one page to the next.
        var games = new Dictionary<int, SiteGame>();
        for (var page = 1; page <= SiteDataRules.MaxGames / SiteDataRules.PageSize; page++)
        {
            var found = await site.LibraryPageAsync(page, link);
            foreach (var game in found.Items)
            {
                games[game.Id] = game;
            }

            if (found.Items.Count == 0 || page * SiteDataRules.PageSize >= found.Total)
            {
                break;
            }
        }

        return new LibrarySnapshot(
            _clock.GetUtcNow(), account, await site.ProgressAsync(link), [.. games.Values], await site.MedalsAsync(link),
            await site.GeneralAchievementsAsync(link))
        {
            Recent = await ReadRecentAsync(site, recent, link),
        };
    }

    // Without them the rest is still shown, with what was read of them before.
    private async Task<IReadOnlyList<SiteRecentAchievement>?> ReadRecentAsync(
        ILibrarySite site, IReadOnlyList<SiteRecentAchievement>? recent, CancellationToken link)
    {
        try
        {
            return await site.RecentAchievementsAsync(link);
        }
        catch (ApiException exception) when (exception.Kind != ApiFailure.Unauthorized && !link.IsCancellationRequested)
        {
            _log.Write("LibraryReader.Recent", exception);
            return recent;
        }
    }

    private async Task ReadGameAsync()
    {
        if (_opened is not { } gameId)
        {
            return;
        }

        var link = _link;
        var generation = _cache.Generation;
        var changes = _changes;
        try
        {
            if (Game is null)
            {
                var kept = await Task.Run(() => _cache.LoadGame(gameId));
                if (generation != _cache.Generation || _opened != gameId)
                {
                    return;
                }

                _game = kept;
                Notify();
            }

            if (link.IsCancellationRequested)
            {
                return;
            }

            var site = _site();
            var read = await Task.Run(
                async () => new GameSnapshot(
                    _clock.GetUtcNow(), await site.GameAsync(gameId, link), await site.AchievementsAsync(gameId, link),
                    await site.SavesAsync(gameId, link)),
                link);
            if (changes != _changes)
            {
                _opening.Again();
                return;
            }

            await Task.Run(() => _cache.SaveGame(read, generation));
            if (IsStale(link, generation) || _opened != gameId || changes != _changes)
            {
                return;
            }

            Reads++;
            (_game, GameFailure) = (read, null);
        }
        catch (ApiException exception) when (!IsStale(link, generation) && _opened == gameId)
        {
            _log.Write("LibraryReader.Game", exception);
            GameFailure = exception.Kind;
            if (exception.Kind == ApiFailure.Unauthorized)
            {
                _lost(link);
            }
            else if (exception.Code == GameNotFound && !_isMissing)
            {
                // Taken out on the site: the next reading takes it out here too. Once, because that reading opens it again.
                _isMissing = true;
                Invalidate();
            }
        }
        catch (Exception exception)
        {
            _log.Write("LibraryReader.Game", exception);
        }
    }

    private async Task RetryAsync(TimeSpan wait, CancellationToken link)
    {
        _retry?.Cancel();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(link);
        _retry = stop;
        var isDue = false;
        try
        {
            await Task.Delay(wait, _clock, stop.Token);
            isDue = true;
        }
        catch (OperationCanceledException)
        {
            // Another reading took its place, or the link ended.
        }

        if (_retry == stop)
        {
            _retry = null;
            if (isDue)
            {
                await RefreshAsync();
            }
        }
    }

    private void Notify() => _onUi(() => Changed?.Invoke());
}
