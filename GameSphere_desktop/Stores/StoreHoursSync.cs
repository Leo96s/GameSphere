using GameSphere_desktop.Discovery;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Stores;

public enum EpicLinkResult
{
    Linked,
    SessionMissing,
    SessionExpired,
    Unavailable,
    /// <summary>The PC stopped being linked meanwhile.</summary>
    Cancelled,
}

/// <summary>A game of the Epic account that can be brought to the library.</summary>
/// <param name="Minutes">What the site would get for it.</param>
/// <param name="IsInLibrary">Its hours are not for this list to change.</param>
/// <param name="CountedFrom">Where the hours of the one in the library come from.</param>
public sealed record EpicOffer(string AppName, string Title, int Minutes, bool IsInLibrary, SitePlayTimeSource? CountedFrom);

/// <param name="Failure">Why there is no list.</param>
/// <param name="Nameless">The games left out because nobody gave their name.</param>
public sealed record EpicOffers(EpicFailure Failure, IReadOnlyList<EpicOffer> Games, int Nameless);

/// <param name="IsDecided">The person said which game it is, or that only the name counts.</param>
public sealed record EpicPick(string AppName, string Title, int Minutes, bool IsDecided = false, int? CatalogId = null);

/// <summary>A name that can be more than one game of the catalogue.</summary>
public sealed record EpicDoubt(string AppName, IReadOnlyList<CatalogMatch> Candidates);

/// <param name="Added">How many went into the library.</param>
public sealed record EpicBrought(int Added, IReadOnlyList<EpicDoubt> Doubts, ApiFailure? Failure = null)
{
    /// <summary>The games that this call added to the library.</summary>
    public IReadOnlyList<string> Apps { get; init; } = [];

    /// <summary>The picked games that were already there, or that are the same as another one.</summary>
    public IReadOnlyList<string> AlreadyThere { get; init; } = [];
}

/// <summary>
/// Catches up the hours of the stores: asks the site to read Steam, reads Epic when the person linked it, reads what Steam
/// counted here for games added from outside, and sends the totals of the games. Used in the thread of the window, where <see cref="Changed"/> runs.
/// </summary>
public sealed class StoreHoursSync
{
    private const string Epic = "epic";
    private const string Heroic = "heroic";
    private const string SteamShortcut = "steam-shortcut";
    private const string SteamOfficial = "steam-official";
    private const string GameNotFound = "game_not_found";
    private const string SteamAppMismatch = "steam_app_mismatch";
    private const string CatalogUnavailable = "catalog_unavailable";
    // The most that the server accepts.
    private const int MaxMinutes = 6_000_000;
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan RetryAfterFailure = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ShortestWait = TimeSpan.FromSeconds(30);
    private readonly Func<IStoreSite> _site;
    private readonly HeroicSession _heroic;
    private readonly EpicPlayTimeClient _epic;
    private readonly SteamShortcutHours _shortcuts;
    private readonly LocalState _state;
    private readonly TimeProvider _clock;
    private readonly IErrorLog _log;
    private readonly Action<CancellationToken> _refused;
    private readonly Func<IReadOnlyList<SiteGame>?> _listed;
    private readonly Func<IReadOnlySet<Guid>> _busyHere;
    private readonly Action _siteChanged;
    private readonly Action<Action> _onUi;
    // One run, unlinking or bringing of games at a time, so that nothing sends what another just took out.
    private readonly SemaphoreSlim _turn = new(1);
    private readonly HashSet<Guid> _played = [];
    // Since the app opened. The others go again, also when unchanged, because the site can have lost them.
    private readonly HashSet<(int GameId, string Store)> _sentHere = [];
    private readonly Dictionary<int, (int Account, int Heroic)> _parts = [];
    private readonly Dictionary<int, int> _caughtUp = [];
    // The numbers of the official totals. Never kept on disk.
    private readonly Dictionary<int, int> _officialSent = [];
    // What the site said is of another game, which is not asked again.
    private readonly HashSet<(int GameId, int SteamAppId, int Minutes)> _mismatched = [];
    // Sent to import when the site did not have them, with no sure answer yet: it may have added them.
    private readonly HashSet<string> _unanswered = [];
    private readonly ViewModels.WorkInProgress _work;
    private bool _hasFailed;
    private CancellationToken _link = new(canceled: true);
    // One timer for the reading that waits for its time.
    private ITimer? _later;
    private bool _isLater;
    // A total failed with the site awake: how long until it goes again, whenever the last reading was.
    private TimeSpan? _again;
    private bool _isRetry;
    private bool _isAsked;
    private int _runs;

    internal StoreHoursSync(
        Func<IStoreSite> site, HeroicSession heroic, EpicPlayTimeClient epic, SteamShortcutHours shortcuts, LocalState state,
        TimeProvider clock, IErrorLog log,
        Action<CancellationToken> refused, Func<IReadOnlyList<SiteGame>?> listed, Func<IReadOnlySet<Guid>> busyHere,
        Action siteChanged, Action<Action> onUi, ViewModels.WorkInProgress work)
    {
        _work = work;
        (_site, _heroic, _epic, _shortcuts, _state, _clock, _log) = (site, heroic, epic, shortcuts, state, clock, log);
        (_refused, _listed, _busyHere, _siteChanged, _onUi) = (refused, listed, busyHere, siteChanged, onUi);
    }

    public event Action? Changed;

    public StoreState State => _state.Stores;

    public bool IsReading => _runs > 0;

    /// <summary>The site asked to wait in the last reading of Steam.</summary>
    public bool IsSteamLimited { get; private set; }

    /// <summary>There is a session of Heroic. Only the existence of its file was looked at.</summary>
    public bool HasSession { get; private set; }

    /// <summary>What a later reading found that was played without the app, by game. Only while the app runs.</summary>
    public IReadOnlyDictionary<int, int> CaughtUp => _caughtUp;

    /// <summary>The last reading did not get all it wanted.</summary>
    public bool HasFailed => _hasFailed || State.EpicFailure != EpicFailure.None
        || State.Steam is SteamReading.Private or SteamReading.Unavailable or SteamReading.Offline;

    /// <summary>The Epic total and the time of Heroic in the last total of a game. Null when not read yet.</summary>
    public (int Account, int Heroic)? PartsOf(int gameId) => _parts.TryGetValue(gameId, out var parts) ? parts : null;

    /// <summary>The PC is linked until <paramref name="link"/> is cancelled.</summary>
    internal void Activate(CancellationToken link)
    {
        _link = link;
        _ = LookForSessionAsync();
        Request();
    }

    /// <summary>Forgets the account. The state is cleared by who calls.</summary>
    internal void Forget()
    {
        StopWaiting();
        _isAsked = false;
        _played.Clear();
        _sentHere.Clear();
        _parts.Clear();
        _caughtUp.Clear();
        _unanswered.Clear();
        _officialSent.Clear();
        _mismatched.Clear();
        _hasFailed = false;
        IsSteamLimited = false;
    }

    internal void Played(Guid game) => _played.Add(game);

    /// <summary>The person removed the game from the library. The state is saved by who calls.</summary>
    internal void Removed(int gameId)
    {
        ForgetGame(gameId);
        _sentHere.RemoveWhere(sent => sent.GameId == gameId);
        _parts.Remove(gameId);
        _caughtUp.Remove(gameId);
        _officialSent.Remove(gameId);
        Notify();
    }

    public async Task LookForSessionAsync()
    {
        var found = await Task.Run(_heroic.Exists);
        if (found != HasSession)
        {
            HasSession = found;
            Notify();
        }
    }

    /// <summary>The person asked for Steam to be read now, so the time between readings does not count.</summary>
    public async Task<SteamReading> ReadSteamNowAsync()
    {
        using var working = _work.Exchange();
        var link = _link;
        if (link.IsCancellationRequested)
        {
            return State.Steam;
        }

        try
        {
            await _turn.WaitAsync(link);
            try
            {
                var (isChanged, isRefused) = await ReadSteamAsync(link);
                if (isRefused)
                {
                    _refused(link);
                }
                else
                {
                    await SaveAsync();
                    if (isChanged)
                    {
                        _siteChanged();
                    }
                }
            }
            finally
            {
                _turn.Release();
            }
        }
        catch (OperationCanceledException) when (link.IsCancellationRequested)
        {
            // The app is closing or the PC was unlinked.
        }

        return State.Steam;
    }

    /// <summary>Reads now, or when 10 minutes passed since the last reading.</summary>
    public void Request() => _ = UpdateAsync();

    /// <summary>The server is back: a run that failed goes again now, without waiting for its time.</summary>
    internal void Resume()
    {
        if (!_link.IsCancellationRequested && _hasFailed && _runs == 0)
        {
            _ = RunNowAsync(_link, totals: null);
        }
    }

    /// <returns>False when it is too soon, and then it reads later.</returns>
    public Task<bool> UpdateAsync()
    {
        var link = _link;
        if (link.IsCancellationRequested)
        {
            return Task.FromResult(true);
        }

        if (IsReading)
        {
            _isAsked = true;
            return Task.FromResult(true);
        }

        var now = _clock.GetUtcNow();
        // A time still to come is of a clock that was put back.
        if (State.AskedAt is { } asked && asked <= now && asked + Interval - now is var wait && wait > TimeSpan.Zero)
        {
            Later(wait);
            return Task.FromResult(false);
        }

        return RunNowAsync(link, totals: null);
    }

    /// <summary>Only after the person confirmed: from here on the session is read.</summary>
    public async Task<EpicLinkResult> LinkEpicAsync()
    {
        using var working = _work.Exchange();
        var link = _link;
        if (link.IsCancellationRequested)
        {
            return EpicLinkResult.Cancelled;
        }

        var (totals, failure) = await ReadEpicAsync(link);
        if (link.IsCancellationRequested)
        {
            return EpicLinkResult.Cancelled;
        }

        if (totals is null)
        {
            return failure switch
            {
                EpicFailure.SessionMissing => EpicLinkResult.SessionMissing,
                EpicFailure.SessionExpired => EpicLinkResult.SessionExpired,
                _ => EpicLinkResult.Unavailable,
            };
        }

        _state.UpdateStores(state => state with { IsEpicLinked = true, EpicFailure = EpicFailure.None });
        await SaveAsync();
        // At once, whenever the last one was.
        await RunNowAsync(link, totals);
        return link.IsCancellationRequested ? EpicLinkResult.Cancelled : EpicLinkResult.Linked;
    }

    /// <returns>What stopped it, and then nothing changed. Null when it was done.</returns>
    public async Task<ApiFailure?> UnlinkEpicAsync()
    {
        using var working = _work.Exchange();
        var link = _link;
        try
        {
            await _turn.WaitAsync(link);
        }
        catch (OperationCanceledException)
        {
            return null;
        }

        try
        {
            await Task.Run(() => _site().RemoveEpicHoursAsync(link), link);
            if (link.IsCancellationRequested)
            {
                return null;
            }

            // With all the totals forgotten, the reading below sends the Epic games with the time of Heroic.
            _state.UpdateStores(state => state with
            {
                IsEpicLinked = false, EpicReadAt = null, EpicFailure = EpicFailure.None, Sent = [],
            });
            _sentHere.Clear();
            _parts.Clear();
            _caughtUp.Clear();
            _unanswered.Clear();
            await SaveAsync();
            _siteChanged();
            // At once and without waiting for it, so that no game stays without the time of Heroic. It starts after this turn.
            _ = RunNowAsync(link, totals: null);
            return null;
        }
        catch (OperationCanceledException) when (link.IsCancellationRequested)
        {
            return null;
        }
        catch (ApiException exception)
        {
            _log.Write("Stores.Unlink", exception);
            if (exception.Kind == ApiFailure.Unauthorized)
            {
                _refused(link);
            }

            return exception.Kind;
        }
        finally
        {
            _turn.Release();
            Notify();
        }
    }

    /// <summary>The games of the Epic account with hours and a name, the longest first. Only with Epic linked.</summary>
    public async Task<EpicOffers> OffersAsync()
    {
        var link = _link;
        if (link.IsCancellationRequested || !State.IsEpicLinked)
        {
            return new EpicOffers(EpicFailure.Unavailable, [], 0);
        }

        var (totals, failure) = await ReadEpicAsync(link);
        if (totals is null || link.IsCancellationRequested)
        {
            return new EpicOffers(failure, [], 0);
        }

        var (names, times) = await Task.Run(() => (_heroic.EpicNames(), _heroic.Times()));
        var listed = _listed();
        var byId = listed?.ToDictionary(game => game.Id);
        var byTitle = new Dictionary<string, SiteGame>();
        foreach (var game in listed ?? [])
        {
            if (GameTitle.Key(game.Title, isProgram: false) is { } key)
            {
                byTitle.TryAdd(key, game);
            }
        }

        var known = Known().Where(game => game.Runner == HeroicRunner.Legendary && (byId is null || byId.ContainsKey(game.GameId)))
            .GroupBy(game => game.App).ToDictionary(group => group.Key, group => group.First().GameId);
        var localTitles = _state.Games.Where(game => game.Status == LocalGameStatus.InLibrary && byId is null)
            .Select(game => GameTitle.Key(game.Title, game.IsProgram)).OfType<string>().ToHashSet();
        var offers = new List<EpicOffer>();
        var nameless = 0;
        foreach (var (app, minutes) in totals)
        {
            if (minutes < 1 || names.Extras.Contains(app))
            {
                continue;
            }

            if (!names.Titles.TryGetValue(app, out var title))
            {
                nameless++;
                continue;
            }

            var key = GameTitle.Key(title, isProgram: false);
            var same = known.TryGetValue(app, out var id) ? byId?.GetValueOrDefault(id)
                : key is null ? null : byTitle.GetValueOrDefault(key);
            offers.Add(new EpicOffer(
                app, title, Total(minutes, times.NotSentToEpic.GetValueOrDefault(app)),
                known.ContainsKey(app) || same is not null || (key is not null && localTitles.Contains(key)),
                same?.PlayTime.SelectedSource));
        }

        return new EpicOffers(
            EpicFailure.None,
            [.. offers.OrderByDescending(offer => offer.Minutes).ThenBy(offer => offer.Title, StringComparer.CurrentCultureIgnoreCase)],
            nameless);
    }

    /// <summary>Adds the picked games to the library, without hours, and then sends their totals as the ones of Epic.</summary>
    public async Task<EpicBrought> BringAsync(IReadOnlyList<EpicPick> picks)
    {
        using var working = _work.Exchange();
        var link = _link;
        var apps = new List<string>();
        var alreadyThere = new List<string>();
        var doubts = new List<EpicDoubt>();
        try
        {
            await _turn.WaitAsync(link);
        }
        catch (OperationCanceledException)
        {
            return new EpicBrought(0, []);
        }

        try
        {
            // Unlinking Epic can have had the turn before.
            if (!State.IsEpicLinked)
            {
                return Result();
            }

            // With the answer that the site did not have it, when that is known.
            var ready = picks.Where(pick => pick.IsDecided).Select(pick => (Pick: pick, IsAbsent: IsNotListed(pick))).ToList();
            var found = new List<(EpicPick Pick, int GameId)>();
            foreach (var group in picks.Where(pick => !pick.IsDecided).Chunk(GameSphereApi.MaxMatched))
            {
                var answers = await Task.Run(
                    () => _site().MatchAsync([.. group.Select(pick => new GameToMatch(pick.Title, null))], link), link);
                foreach (var (pick, answer) in group.Zip(answers))
                {
                    // One that the site already has is left as it is, with its hours, unless it was added from here.
                    if (answer.GameId is { } id)
                    {
                        if (_unanswered.Contains(pick.AppName))
                        {
                            found.Add((pick, id));
                        }
                        else
                        {
                            alreadyThere.Add(pick.AppName);
                        }
                    }
                    else if (answer.Match is null && answer.Candidates.Count > 0)
                    {
                        doubts.Add(new EpicDoubt(pick.AppName, answer.Candidates));
                    }
                    else
                    {
                        ready.Add((pick with { CatalogId = answer.Match?.CatalogId }, IsAbsent: true));
                    }
                }
            }

            await PairAsync(link, found, apps, alreadyThere);
            foreach (var group in ready.Chunk(GameSphereApi.MaxImported))
            {
                if (!State.IsEpicLinked)
                {
                    break;
                }

                var earlier = group.Select(item => item.Pick.AppName).Where(_unanswered.Contains).ToHashSet();
                var first = group.Where(item => item.IsAbsent && !earlier.Contains(item.Pick.AppName))
                    .Select(item => item.Pick.AppName).ToList();
                _unanswered.UnionWith(first);
                IReadOnlyList<ImportedGame> answers;
                try
                {
                    answers = await Task.Run(
                        () => _site().ImportAsync(
                            [.. group.Select(item => new GameToImport(item.Pick.Title, item.Pick.CatalogId, null, null))], link),
                        link);
                }
                catch (ApiException exception)
                    when (exception.Kind is ApiFailure.Rejected or ApiFailure.Limited or ApiFailure.Unauthorized)
                {
                    // The site did nothing this time.
                    _unanswered.ExceptWith(first);
                    throw;
                }

                link.ThrowIfCancellationRequested();
                var added = new List<(EpicPick Pick, int GameId)>();
                foreach (var (item, answer) in group.Zip(answers))
                {
                    // Not new after a try without an answer: that one had added it.
                    var isLost = earlier.Contains(item.Pick.AppName);
                    _unanswered.Remove(item.Pick.AppName);
                    if (answer.IsNew || isLost)
                    {
                        added.Add((item.Pick, answer.GameId));
                    }
                    else
                    {
                        alreadyThere.Add(item.Pick.AppName);
                    }
                }

                await PairAsync(link, added, apps, alreadyThere);
            }

            return Result();
        }
        catch (OperationCanceledException) when (link.IsCancellationRequested)
        {
            return Result();
        }
        catch (ApiException exception)
        {
            if (link.IsCancellationRequested)
            {
                return Result();
            }

            _log.Write("Stores.Bring", exception);
            if (exception.Kind == ApiFailure.Unauthorized)
            {
                _refused(link);
            }
            else
            {
                _hasFailed = true;
                Later(Interval);
            }

            return Result(exception.Kind);
        }
        finally
        {
            _turn.Release();
            if (apps.Count > 0)
            {
                _siteChanged();
            }

            Notify();
        }

        EpicBrought Result(ApiFailure? failure = null) =>
            new(apps.Count, doubts, failure) { Apps = apps, AlreadyThere = alreadyThere };
    }

    // A candidate picked in a doubt can be a game that the library already has.
    private bool IsNotListed(EpicPick pick)
    {
        var key = GameTitle.Key(pick.Title, isProgram: false);
        return _listed() is { } listed && !listed.Any(game =>
            (pick.CatalogId is { } catalog && game.CatalogId == catalog) || GameTitle.Key(game.Title, isProgram: false) == key);
    }

    /// <summary>Notes which game of the site each pick became, and sends its hours.</summary>
    private async Task PairAsync(
        CancellationToken link, IReadOnlyList<(EpicPick Pick, int GameId)> added, List<string> apps, List<string> alreadyThere)
    {
        link.ThrowIfCancellationRequested();
        var taken = State.Brought.Select(game => game.GameId).ToHashSet();
        var brought = new List<(EpicPick Pick, BroughtGame Game)>();
        foreach (var (pick, gameId) in added)
        {
            _unanswered.Remove(pick.AppName);
            // Two games of the account can be one in the site.
            if (taken.Add(gameId))
            {
                brought.Add((pick, new BroughtGame(pick.AppName, pick.Title, gameId)));
                apps.Add(pick.AppName);
            }
            else
            {
                alreadyThere.Add(pick.AppName);
            }
        }

        if (brought.Count == 0)
        {
            return;
        }

        // Before their hours, so that the next reading sends them if this one fails.
        _state.UpdateStores(state => state with
        {
            Brought = [.. state.Brought.Where(old => brought.TrueForAll(item => item.Game.AppName != old.AppName)),
                .. brought.Select(item => item.Game)],
        });
        await SaveAsync();
        foreach (var (pick, game) in brought)
        {
            if (!State.IsEpicLinked)
            {
                return;
            }

            await Task.Run(() => _site().SendStoreHoursAsync(game.GameId, Epic, pick.Minutes, link), link);
            Accept(link, new SentHours(game.GameId, Epic, pick.Minutes));
        }

        await SaveAsync();
    }

    private static int Total(int account, int heroic) => (int)Math.Min((long)account + heroic, MaxMinutes);

    private void Later(TimeSpan wait)
    {
        if (_isLater)
        {
            return;
        }

        _later?.Dispose();
        _later = _clock.CreateTimer(_ => _onUi(Due), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _later.Change(wait, Timeout.InfiniteTimeSpan);
        _isLater = true;
    }

    private void Due()
    {
        if (!_isLater)
        {
            return;
        }

        _isLater = false;
        if (_isRetry && !_link.IsCancellationRequested && _runs == 0)
        {
            _ = RunNowAsync(_link, totals: null);
        }
        else
        {
            Request();
        }
    }

    private void StopWaiting()
    {
        (_isLater, _isRetry) = (false, false);
        _later?.Change(Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
    }

    private async Task<bool> RunNowAsync(CancellationToken link, IReadOnlyDictionary<string, int>? totals)
    {
        // This run is also the one that was waiting for its time.
        StopWaiting();
        _runs++;
        _hasFailed = false;
        _again = null;
        Notify();
        var isFailed = false;
        try
        {
            await _turn.WaitAsync(link);
            try
            {
                isFailed = await RunAsync(link, totals);
            }
            finally
            {
                _turn.Release();
            }
        }
        catch (OperationCanceledException) when (link.IsCancellationRequested)
        {
            // The app is closing or the PC was unlinked.
        }
        catch (Exception exception)
        {
            // A reading that fails stops nothing else.
            _log.Write("Stores.Read", exception);
            isFailed = true;
        }

        _runs--;
        if (isFailed && !link.IsCancellationRequested)
        {
            _hasFailed = true;
            Later(_again ?? Interval);
            _isRetry = _again is not null;
        }

        Notify();
        if (_isAsked)
        {
            _isAsked = false;
            Request();
        }

        return true;
    }

    /// <returns>True when something that can work later did not now.</returns>
    private async Task<bool> RunAsync(CancellationToken link, IReadOnlyDictionary<string, int>? totals)
    {
        link.ThrowIfCancellationRequested();
        _state.UpdateStores(state => state with { AskedAt = _clock.GetUtcNow() });
        await SaveAsync();
        var (isChanged, isRefused) = await ReadSteamAsync(link);
        if (isRefused)
        {
            _refused(link);
            return false;
        }

        var isFailed = State.Steam is SteamReading.Unavailable or SteamReading.Offline;
        var failure = EpicFailure.None;
        var isLinked = State.IsEpicLinked;
        if (isLinked && totals is null)
        {
            (totals, failure) = await ReadEpicAsync(link);
        }

        link.ThrowIfCancellationRequested();
        var times = await Task.Run(_heroic.Times, link);
        var shortcuts = await ReadShortcutsAsync(link);
        var numbers = shortcuts.Where(game => game.SteamAppId is not null)
            .ToLookup(game => game.GameId)
            .ToDictionary(group => group.Key, group => group.MaxBy(game => game.Official)!.SteamAppId!.Value);
        var isAnswered = false;
        var isCatalogDown = false;
        foreach (var hours in Wanted(isLinked, totals, times, shortcuts, numbers))
        {
            link.ThrowIfCancellationRequested();
            // Each official total needs the catalogue, so after one refusal for it the others wait for the next reading.
            if (isCatalogDown && hours.Store == SteamOfficial)
            {
                continue;
            }

            try
            {
                var listed = _listed()?.FirstOrDefault(game => game.Id == hours.GameId)?.PlayTime.Minutes;
                var isBusy = IsBusyHere(hours.GameId);
                var before = State.Sent.FirstOrDefault(sent => sent.GameId == hours.GameId && sent.Store == hours.Store);
                var number = hours.Store == SteamOfficial ? numbers[hours.GameId] : (int?)null;
                var answer = await Task.Run(
                    () => number is { } appId
                        ? _site().SendOfficialSteamHoursAsync(hours.GameId, appId, hours.Minutes, link)
                        : _site().SendStoreHoursAsync(hours.GameId, hours.Store, hours.Minutes, link), link);
                Accept(link, hours);
                if (number is { } sent)
                {
                    _officialSent[hours.GameId] = sent;
                }
                (isChanged, isAnswered) = (true, true);
                // Only a total that grew says that something was played.
                if (hours.Store == Epic && hours.Minutes > before?.Minutes && !isBusy && answer.Minutes - listed is { } more and > 0)
                {
                    _caughtUp[hours.GameId] = more;
                }
            }
            catch (ApiException exception)
            {
                // Nothing of an account that was unlinked meanwhile is written.
                link.ThrowIfCancellationRequested();
                _log.Write("Stores.Send", exception);
                if (exception.Kind == ApiFailure.Unauthorized)
                {
                    _refused(link);
                    return false;
                }

                if (exception.Code == GameNotFound)
                {
                    ForgetGame(hours.GameId);
                }
                // An answer, and not a failure: the number of the program is of another game.
                else if (exception.Code == SteamAppMismatch && hours.Store == SteamOfficial)
                {
                    _mismatched.Add((hours.GameId, numbers[hours.GameId], hours.Minutes));
                }
                else
                {
                    isFailed = true;
                    if (exception.Kind is ApiFailure.Server or ApiFailure.Limited)
                    {
                        var wait = exception.RetryAfter is { } asked && asked > TimeSpan.Zero
                            ? (asked > ShortestWait ? asked : ShortestWait)
                            : RetryAfterFailure;
                        _again = _again > wait ? _again : wait;
                    }

                    isCatalogDown |= hours.Store == SteamOfficial && exception.Code == CatalogUnavailable;
                    // The times of Steam go last, and nothing of them is a failure of Epic. The catalogue can be down alone.
                    var isOfSteam = hours.Store is SteamShortcut or SteamOfficial;
                    if (exception.Kind != ApiFailure.Rejected && !(isOfSteam && exception.Kind == ApiFailure.Server))
                    {
                        if (!isOfSteam)
                        {
                            failure = exception.Kind == ApiFailure.Offline ? EpicFailure.Offline : EpicFailure.Unavailable;
                        }

                        break;
                    }
                }
            }
        }

        link.ThrowIfCancellationRequested();
        if (isLinked)
        {
            // With nothing to send, the reading of Steam is what tells that the site is not there.
            if (failure == EpicFailure.None && !isAnswered && State.Steam == SteamReading.Offline)
            {
                failure = EpicFailure.Offline;
            }

            var now = _clock.GetUtcNow();
            _state.UpdateStores(state => state with
            {
                EpicFailure = failure, EpicReadAt = failure == EpicFailure.None ? now : state.EpicReadAt,
            });
        }

        await SaveAsync();
        if (isChanged)
        {
            _siteChanged();
        }

        // An expired session waits for the person.
        return isFailed || failure is EpicFailure.Unavailable or EpicFailure.Offline;
    }

    private async Task<(bool IsChanged, bool IsRefused)> ReadSteamAsync(CancellationToken link)
    {
        var updated = 0;
        SteamReading reading;
        var isLimited = false;
        try
        {
            updated = await Task.Run(() => _site().SyncSteamAsync(link), link);
            reading = SteamReading.Read;
        }
        catch (ApiException exception)
        {
            if (exception.Code != "steam_not_linked")
            {
                _log.Write("Stores.Steam", exception);
            }

            if (exception.Kind == ApiFailure.Unauthorized)
            {
                return (false, true);
            }

            isLimited = exception.Kind == ApiFailure.Limited;
            reading = exception.Code switch
            {
                "steam_not_linked" => SteamReading.NotLinked,
                "steam_private" => SteamReading.Private,
                _ => exception.Kind == ApiFailure.Offline ? SteamReading.Offline : SteamReading.Unavailable,
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Nothing of Steam stops the other stores.
            _log.Write("Stores.Steam", exception);
            reading = SteamReading.Unavailable;
        }

        link.ThrowIfCancellationRequested();
        IsSteamLimited = isLimited;
        var now = _clock.GetUtcNow();
        _state.UpdateStores(state => state with
        {
            Steam = reading, SteamReadAt = reading == SteamReading.Read ? now : state.SteamReadAt,
        });
        Notify();
        return (updated > 0, false);
    }

    private async Task<(IReadOnlyDictionary<string, int>? Totals, EpicFailure Failure)> ReadEpicAsync(CancellationToken link)
    {
        try
        {
            var read = await Task.Run(_heroic.Read, link);
            if (read.Login is not { } login)
            {
                return (null, read.State == HeroicSessionState.Expired ? EpicFailure.SessionExpired : EpicFailure.SessionMissing);
            }

            return (await Task.Run(() => _epic.ReadAsync(login, link), link), EpicFailure.None);
        }
        catch (EpicException exception)
        {
            _log.Write("Stores.Epic", exception);
            return (null, exception.IsExpired ? EpicFailure.SessionExpired : EpicFailure.Unavailable);
        }
        catch (OperationCanceledException) when (link.IsCancellationRequested)
        {
            return (null, EpicFailure.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Only the kind, so that nothing of the request can reach the log.
            _log.Write($"Stores.Epic {exception.GetType().Name}", new EpicException(isExpired: false));
            return (null, EpicFailure.Unavailable);
        }
    }

    /// <summary>The games of the library of which Heroic knows the identity, installed here or brought from Epic.</summary>
    private IEnumerable<(int GameId, HeroicRunner Runner, string App)> Known()
    {
        var stores = State;
        return _state.Games
            .Where(game => game is { Status: LocalGameStatus.InLibrary, GameId: not null, Heroic: not null })
            .Select(game => (game.GameId!.Value, game.Heroic!.Runner, game.Heroic.AppName))
            .Concat(stores.Brought.Select(game => (game.GameId, HeroicRunner.Legendary, game.AppName)))
            .Where(game => !stores.Missing.Contains(game.Item1));
    }

    private async Task<IReadOnlyList<ShortcutTime>> ReadShortcutsAsync(CancellationToken link)
    {
        try
        {
            var games = _state.Games;
            return await Task.Run(() => _shortcuts.Read(games, link), link);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Nothing of this reading stops the other stores.
            _log.Write("Stores.Shortcuts", exception);
            return [];
        }
    }

    /// <summary>The totals that differ from what the site last accepted, the ones of Steam last.</summary>
    private List<SentHours> Wanted(
        bool isLinked, IReadOnlyDictionary<string, int>? totals, HeroicTimes times, IReadOnlyList<ShortcutTime> shortcuts,
        IReadOnlyDictionary<int, int> numbers)
    {
        var wanted = new Dictionary<(int, string), int>();
        foreach (var (gameId, runner, app) in Known())
        {
            var isEpic = isLinked && runner == HeroicRunner.Legendary;
            // Without the total of Epic, nothing is sent of its games.
            if (isEpic && totals is null)
            {
                continue;
            }

            if (isEpic && totals!.TryGetValue(app, out var account))
            {
                var heroic = times.NotSentToEpic.GetValueOrDefault(app);
                _parts[gameId] = (account, heroic);
                Keep(gameId, Epic, Total(account, heroic));
            }
            else
            {
                Keep(gameId, Heroic, Math.Min(times.All.GetValueOrDefault(app), MaxMinutes));
            }
        }

        var missing = State.Missing;
        foreach (var game in shortcuts.Where(game => !missing.Contains(game.GameId)))
        {
            Keep(game.GameId, SteamShortcut, Math.Min(game.Own, MaxMinutes));
            if (game.SteamAppId is { } appId && numbers[game.GameId] == appId)
            {
                Keep(game.GameId, SteamOfficial, Math.Min(game.Official, MaxMinutes));
            }
        }

        var accepted = State.Sent.ToHashSet();
        return [.. wanted.Where(found => found.Value > 0)
            .Select(found => new SentHours(found.Key.Item1, found.Key.Item2, found.Value))
            .Where(hours => !accepted.Contains(hours) || !_sentHere.Contains((hours.GameId, hours.Store)) || HasNewNumber(hours))
            .Where(hours => hours.Store != SteamOfficial || !_mismatched.Contains((hours.GameId, numbers[hours.GameId], hours.Minutes)))];

        bool HasNewNumber(SentHours hours) =>
            hours.Store == SteamOfficial && _officialSent.GetValueOrDefault(hours.GameId) != numbers[hours.GameId];

        void Keep(int gameId, string store, int minutes) =>
            wanted[(gameId, store)] = Math.Max(minutes, wanted.GetValueOrDefault((gameId, store)));
    }

    private bool IsBusyHere(int gameId)
    {
        var busy = _busyHere();
        return _state.Games.Any(game => game.GameId == gameId && (busy.Contains(game.Id) || _played.Contains(game.Id)));
    }

    private void Accept(CancellationToken link, SentHours hours)
    {
        link.ThrowIfCancellationRequested();
        _sentHere.Add((hours.GameId, hours.Store));
        _state.UpdateStores(state => state with
        {
            Sent = [.. state.Sent.Where(old => old.GameId != hours.GameId || old.Store != hours.Store), hours],
        });
    }

    private void ForgetGame(int gameId) => _state.UpdateStores(state => state with
    {
        Sent = [.. state.Sent.Where(sent => sent.GameId != gameId)],
        Brought = [.. state.Brought.Where(game => game.GameId != gameId)],
        Missing = [.. state.Missing, gameId],
    });

    private async Task SaveAsync()
    {
        try
        {
            await Task.Run(_state.Save);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write("Stores.Save", exception);
        }
    }

    private void Notify() => _onUi(() => Changed?.Invoke());
}
