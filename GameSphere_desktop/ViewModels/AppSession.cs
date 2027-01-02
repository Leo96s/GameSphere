using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Records;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Startup;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tracking;
using GameSphere_desktop.Updates;

namespace GameSphere_desktop.ViewModels;

public enum PlaceStatus
{
    Next,
    Searching,
    Done,
    /// <summary>The disk was removed before the search ended.</summary>
    Unplugged,
}

/// <param name="Games">What was found there, each game once.</param>
public sealed record SearchedPlace(SearchPlace Place, PlaceStatus Status, IReadOnlyList<FoundGame> Games);

public enum SessionWork
{
    None,
    Searching,
    /// <summary>The search ended and the games are being sent.</summary>
    Sending,
}

public enum SessionProblem
{
    /// <summary>The state could not be written.</summary>
    Storage,
    /// <summary>The system did not delete the key.</summary>
    Key,
    Unexpected,
    /// <summary>A file of a game that the app changed could not be put back.</summary>
    GameFile,
}

/// <summary>The person says that a game found outside the stores is one.</summary>
/// <param name="Game">The <see cref="LocalGame.Id"/>.</param>
/// <param name="Name">Its name, as found or put right by the person.</param>
public sealed record Validation(Guid Game, string Name);

public enum LinkState
{
    Linked,
    NotLinked,
    /// <summary>The system did not give the key, so nobody knows.</summary>
    KeyUnreadable,
}

/// <summary>
/// Runs the work of the app: search, send, try again, watch the disks and link. Its values only change in the thread of
/// the window, and <see cref="Changed"/> tells when.
/// </summary>
public sealed class AppSession : IDisposable
{
    private static readonly TimeSpan DiskInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(15);
    private readonly AppParts _parts;
    private readonly RetryDelay _delay = new();
    private readonly CancellationTokenSource _closing = new();
    private IServerLink _server;
    // Ends when the PC is unlinked, with everything that needs the key.
    private CancellationTokenSource _link;
    private CancellationTokenSource? _search;
    private CancellationTokenSource? _retry;
    private Task _pairing = Task.CompletedTask;
    // The connected disks that a search already went through.
    private readonly HashSet<string> _knownDisks = new(RealPath.Comparer);
    private bool _isWatching;
    private bool _hasNewLink;
    // The library of the link that ended, only for a removal that the site had already answered.
    private IReadOnlyList<SiteGame>? _lastListed;
    private bool _searchesAgain;
    private int _sending;

    public AppSession(AppParts parts)
    {
        _parts = parts;
        _link = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        _server = Busy.Watch(Connect());
        Background = new BackgroundWork(
            parts.Programs, parts.SaveFolders, parts.Outbox, parts.State, parts.Clock, parts.Log, parts.OnUi,
            token => _server.SendQueueAsync(token), LoseLink, parts.Minecraft, parts.Copies) { IsWaking = () => IsWaking };
        Library = new LibraryReader(
            () => _server.Library, parts.Cache, parts.GetCover, parts.Clock, parts.Log, link => RunApart(() => RefuseKeyAsync(link)),
            () => [.. parts.State.Games.Where(game => game.Status == LocalGameStatus.InLibrary).Select(game => game.GameId).OfType<int>()],
            parts.OnUi) { IsWaking = () => IsWaking, Waiting = () => parts.Outbox.Changes };
        parts.Outbox.ChangesChanged += Library.Redraw;
        parts.Outbox.Answered += game => parts.OnUi(() =>
        {
            if (IsLinked)
            {
                Library.Apply(game);
            }
        });
        if (parts.Wake is { } wake)
        {
            wake.Changed += Notify;
            wake.Settled += answered => parts.OnUi(() =>
            {
                WakeEnded?.Invoke(answered);
                Resume(answered);
            });
        }

        Background.Delivered += Library.Invalidate;
        Changes = new GameChanges(
            () => _server.Edit, () => IsLinked ? _link.Token : new CancellationToken(canceled: true),
            link => RunApart(() => RefuseKeyAsync(link)), parts.Log);
        Account = new AccountCalls(
            () => _server.Account, () => IsLinked ? _link.Token : new CancellationToken(canceled: true),
            link => RunApart(() => RefuseKeyAsync(link)), parts.Log);
        Stores = new StoreHoursSync(
            () => _server.Stores, parts.Heroic, parts.Epic,
            new SteamShortcutHours(parts.Places, () => parts.State.Settings.Folders, parts.Log), parts.State, parts.Clock, parts.Log, link => RunApart(() => RefuseKeyAsync(link)),
            () => Library.ListedBySite,
            () => Background.Playing.Select(game => game.Game).Concat(Background.Pending.Select(item => item.Game)).ToHashSet(),
            Library.Invalidate, parts.OnUi, Busy);
        Records = new SteamRecordSync(
            () => _server.Stores, new SteamRecords(parts.Places, () => parts.State.Settings.Folders, parts.Records, parts.Log),
            () => parts.State.Games, parts.State, parts.Log, () => Background!.IsPaused, link => RunApart(() => RefuseKeyAsync(link)),
            (game, earned) => Background!.Tell(new SessionSummary(game, 0, earned)), () => parts.OnUi(() => Library!.Invalidate()),
            Busy, parts.Clock);
        Background.Looked += Records.Look;
        var steam = new SteamSource(parts.Log);
        RocketLeague = new RocketLeagueLink(new RocketLeagueParts(
            () => parts.State.Settings.RocketLeague,
            async settings =>
            {
                if (!await SaveRocketLeagueAsync(settings))
                {
                    throw new IOException("The choice about Rocket League could not be saved.");
                }
            },
            () => [.. parts.State.Games.Where(game => game.Status == LocalGameStatus.InLibrary
                && Library.Library?.Games.Any(found => found.Id == game.GameId && found.CatalogId == RocketLeagueCatalogId) == true)],
            game => parts.SaveFolders.Of(game).Select(folder => folder.Path),
            game => game.Store == GameStore.Steam
                ? steam.AccountsInUse(
                    [.. parts.Places.Current(), .. parts.State.Settings.Folders.Select(folder => new SearchPlace(folder, PlaceKind.Folder))],
                    CancellationToken.None).Select(id => $"Steam|{id}")
                : parts.Heroic.AccountId() is { } epic ? [$"Epic|{epic}"] : [],
            () => IsLinked && !Background.IsPaused,
            (game, match) => Background.Queue(game, match),
            parts.RocketLeagueBackups, parts.Clock, parts.Log)
        {
            OpenNow = () => Background.OpenNowAsync(),
            OnUi = parts.OnUi,
            SaveQuietly = async settings =>
            {
                if (!await SaveRocketLeagueAsync(settings, isSaid: false))
                {
                    throw new IOException("The choice about Rocket League could not be saved.");
                }
            },
        });
        Background.Looked += (open, _) => RocketLeague.Look(open);
        RocketLeague.Changed += () => parts.OnUi(() => RocketLeagueChanged?.Invoke());
        RunApart(RocketLeague.RecoverAsync);
        Background.Paused += RocketLeague.Pause;
        Background.Finished += () => Records.Request();
        Background.Closed += game =>
        {
            Stores.Played(game);
            Stores.Request();
        };
    }

    /// <summary>The changes that did not reach the site, until the person closes the notice.</summary>
    public IReadOnlyList<LostChange> Lost => _parts.Outbox.Lost;

    public void DismissLost() => _parts.Outbox.DismissLost();

    /// <summary>How many things the site does not have, and since when.</summary>
    public (int Count, DateTimeOffset? Since) Waiting => _parts.Outbox.Waiting;

    /// <summary>Writes a change of the person in this PC, before it is asked of the site.</summary>
    /// <returns>False when it could not be written, and is only in memory.</returns>
    public bool KeepChange(PendingChange change)
    {
        _kept[(change.GameId, change.Field)] = change.Id;
        return _parts.Outbox.QueueChange(change);
    }

    // The last change made in each game and field.
    private readonly Dictionary<(int, ChangeField), Guid> _kept = [];

    /// <summary>What waits is in the file, so it is not lost when the app closes.</summary>
    public bool IsWritten => !_parts.Outbox.IsUnwritten;

    public bool HasChange(int gameId, ChangeField field) =>
        _parts.Outbox.Changes.Any(change => !change.IsHeld && change.GameId == gameId && change.Field == field);

    /// <summary>Asks the site for the change kept of a game and field. Without an answer, it goes later.</summary>
    public async Task<ChangeOutcome<SiteGame?>?> SendChangeAsync(int gameId, ChangeField field)
    {
        var outcome = await Changes.RunAsync(gameId,
            (site, token) => ChangeSending.SendAsync(site, _parts.Outbox, gameId, field, notesRefusal: false, token));
        // The round can have sent it first, and then nothing here says that the site refused it.
        if (outcome is { Failure: null } && _kept.TryGetValue((gameId, field), out var kept)
            && _parts.Outbox.IsRefused(kept, out var refusal))
        {
            outcome = new(null, refusal);
        }

        if (outcome is { Failure: { Kind: not ApiFailure.Rejected } failure })
        {
            Background.RetryLater(failure.RetryAfter);
        }

        return outcome;
    }

    /// <summary>The site set the hours in another way, which is newer than what waited.</summary>
    public void DropHoursChanges(int gameId) =>
        _parts.Outbox.DropChanges(gameId, fields: [ChangeField.Hours, ChangeField.HoursSource]);

    /// <summary>The server is waking up: this is said in place of being offline.</summary>
    public bool IsWaking => _parts.Wake?.IsWaking == true;

    /// <summary><see cref="ServerWake.Settled"/>, in the thread of the window and also for a PC that is not linked.</summary>
    public event Action<bool>? WakeEnded;

    /// <summary>What the person changes in the library.</summary>
    public GameChanges Changes { get; }

    /// <summary>What the person asks of the catalogue, Steam, the contact and the PCs.</summary>
    public AccountCalls Account { get; }

    internal const int RocketLeagueCatalogId = 11198;

    /// <summary>In the thread of the window.</summary>
    public event Action? RocketLeagueChanged;

    /// <summary>The link to Rocket League while it is open.</summary>
    public RocketLeagueLink RocketLeague { get; }

    /// <summary>The hours of Steam, Epic and Heroic.</summary>
    public StoreHoursSync Stores { get; }

    public SteamRecordSync Records { get; }

    /// <summary>The library, the achievements and the level of the account, also without a connection.</summary>
    public LibraryReader Library { get; }

    public event Action? Changed;

    /// <summary>What is being done now.</summary>
    public WorkInProgress Busy { get; } = new();

    /// <summary>The site no longer accepts this PC. Not raised when the person unlinks it here.</summary>
    public event Action? LinkLost;

    /// <summary>The games being followed, what waits to be sent and the questions about saves.</summary>
    public BackgroundWork Background { get; }

    /// <summary>The full copies of worlds and of big saves.</summary>
    public CopyService Copies => _parts.Copies;

    public AppSettings Settings => _parts.State.Settings;

    public IUpdater Updater => _parts.Updater;

    public IAutostart Autostart => _parts.Autostart;

    public IReadOnlyList<string> RestartArguments => _parts.RestartArguments;

    public IErrorLog Log => _parts.Log;

    /// <summary>A PC is being linked.</summary>
    public bool IsPairing => !_pairing.IsCompleted;

    public TimeProvider Clock => _parts.Clock;

    public IReadOnlyList<LocalGame> Games => _parts.State.Games;

    public bool IsLinked { get; private set; }

    public SessionWork Work { get; private set; }

    /// <summary>The games outside the stores that wait for the person. Nothing of them was sent.</summary>
    public IReadOnlyList<LocalGame> ToValidate => [.. Games.Where(game => game.Status == LocalGameStatus.ToValidate)];

    /// <summary>Something is being sent, during a search or not.</summary>
    public bool IsSending => _sending > 0;

    /// <summary>The places of the last search.</summary>
    public IReadOnlyList<SearchedPlace> Places { get; private set; } = [];

    /// <summary>What the last search found, or found so far.</summary>
    public IReadOnlyList<FoundGame> Found { get; private set; } = [];

    /// <summary>The programs that are not games.</summary>
    public IReadOnlyList<string> LeftOut { get; private set; } = [];

    /// <summary>What stopped the last sending.</summary>
    public ApiFailure? Failure { get; private set; }

    public SessionProblem? Problem { get; private set; }

    /// <summary>The page to confirm the code has to be opened by hand.</summary>
    public bool BrowserFailed { get; private set; }

    /// <summary>Reads the key and, when there is one, goes on with what was left to do.</summary>
    public async Task<LinkState> StartAsync()
    {
        if (!_isWatching)
        {
            _isWatching = true;
            RunApart(WatchDisksAsync);
            RunApart(Copies.StartAsync);
        }

        try
        {
            if (await Task.Run(_server.LoadKeyAsync))
            {
                BeginLink();
            }
        }
        catch (KeyStoreException exception)
        {
            _parts.Log.Write("Session.Key", exception);
            return LinkState.KeyUnreadable;
        }

        Notify();
        if (!IsLinked)
        {
            ForgetAccount();
            return LinkState.NotLinked;
        }

        RunApart(CheckAndSendAsync);
        return LinkState.Linked;
    }

    /// <exception cref="ApiException">The code could not be asked for.</exception>
    public Task<PairingOutcome> PairAsync(string pcName, Action<PairingCode> show, CancellationToken cancellationToken)
    {
        var pairing = LinkAsync(pcName, show, cancellationToken);
        _pairing = pairing;
        return pairing;
    }

    /// <summary>
    /// Only for a PC that is not linked, because the key belongs to the address. A link that was cancelled can still end
    /// linked, and then the address stays.
    /// </summary>
    public async Task<LinkState> ChangeAddressAsync(ServerAddress address)
    {
        if (IsLinked)
        {
            throw new InvalidOperationException("The PC is linked.");
        }

        while (!_pairing.IsCompleted)
        {
            // Its errors belong to who started it.
            await _pairing.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
        }

        if (IsLinked)
        {
            return LinkState.Linked;
        }

        // Together, so that no link can start with the old address in between.
        _parts.State.Settings = Settings with { Address = address };
        _server.Dispose();
        _server = Busy.Watch(Connect());
        _parts.Wake?.Reset();
        await SaveAsync();
        return await StartAsync();
    }

    /// <summary>Searches every disk and every folder of the person, and sends what is found.</summary>
    public async Task SearchAsync()
    {
        if (!IsLinked || Work != SessionWork.None)
        {
            return;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_link.Token);
        _search = stop;
        _hasNewLink = false;
        Places = [];
        Found = [];
        Failure = null;
        Work = SessionWork.Searching;
        Notify();
        try
        {
            SearchPlace[] places = [.. await Task.Run(_parts.Places.Current, stop.Token), .. Settings.Folders.Select(AsPlace)];
            Places = [.. places.Select(place => new SearchedPlace(place, PlaceStatus.Next, []))];
            _knownDisks.UnionWith(DisksOf(places));
            Notify();

            var result = await _parts.Find(places, new Progress(this, stop), stop.Token);
            // Read here, in the thread of the window, where these lists change.
            var busy = Background.Playing.Select(game => game.Game).Concat(Background.Pending.Select(item => item.Game)).ToHashSet();
            await Task.Run(() => _parts.State.Merge(result.Games, busy), stop.Token);
            Found = AsKept(result.Games);
            LeftOut = result.LeftOut;
            if (!Settings.HasSearched)
            {
                await ChangeSettingsAsync(settings => settings with { HasSearched = true });
            }

            await FindUnpluggedAsync(stop.Token);
            Work = SessionWork.Sending;
            Notify();
            await DeliverAsync(_server.ImportAsync);
            // Also without new games: the search may have learnt how Heroic knows one.
            Stores.Request();
            Records.Request();
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The person stopped it, or the PC is no longer linked. What was already decided stays.
        }
        finally
        {
            _search = null;
            Work = SessionWork.None;
            Notify();
            if (_searchesAgain)
            {
                _searchesAgain = false;
                RunApart(SearchAsync);
            }
        }
    }

    /// <summary>Adds a folder to every search and searches again.</summary>
    public async Task AddFolderAsync(string path)
    {
        if (!Settings.Folders.Contains(path, RealPath.Comparer))
        {
            await ChangeSettingsAsync(settings => settings with { Folders = [.. settings.Folders, path] });
        }

        // The disk watch can have started a search while the person was choosing.
        if (Work != SessionWork.None)
        {
            _searchesAgain = true;
            return;
        }

        await SearchAsync();
    }

    /// <summary>The games that were found there stay.</summary>
    public Task RemoveFolderAsync(string path) =>
        ChangeSettingsAsync(settings => settings with { Folders = [.. settings.Folders.Where(folder => folder != path)] });

    public void StopSearch()
    {
        _searchesAgain = false;
        _search?.Cancel();
    }

    /// <summary>Sends what waits, without waiting for the next try.</summary>
    public Task SendAsync() => IsLinked && Games.Any(game => game.Status == LocalGameStatus.Waiting)
        ? DeliverAsync(_server.ImportAsync)
        : Task.CompletedTask;

    /// <summary>Keeps what the person chose and sends it.</summary>
    public async Task ConfirmAsync(IReadOnlyList<Choice> choices)
    {
        // A search can have recognised a game in the meantime.
        var open = Games.Where(game => game.Status == LocalGameStatus.ToConfirm).Select(game => game.Id).ToHashSet();
        var valid = choices.Where(choice => open.Contains(choice.Game)).ToList();
        if (valid.Count > 0)
        {
            await DeliverAsync(token => _server.ConfirmAsync(valid, token));
        }
    }

    /// <summary>Keeps that these are games, with their names, and sends them. It works without a connection.</summary>
    /// <exception cref="ArgumentException">A name has nothing to show. None is kept.</exception>
    public async Task ValidateAsync(IReadOnlyList<Validation> validations)
    {
        var names = validations.Select(validation => (validation.Game, Name: GameTitle.Clean(validation.Name))).ToList();
        if (names.Exists(found => found.Name is null))
        {
            throw new ArgumentException("A game has no name.", nameof(validations));
        }

        foreach (var (id, name) in names)
        {
            _parts.State.Update(id, game =>
            {
                if (game.Status != LocalGameStatus.ToValidate)
                {
                    return game;
                }

                var validated = game with
                {
                    Title = name!, Status = LocalGameStatus.Waiting, IsValidated = true, NeedsConfirmation = false,
                };
                // With the name of a game that was removed, it waits for the person in the preferences.
                return _parts.State.IsRemoved(validated) ? validated.Removed() : validated;
            });
        }

        await SaveAsync();
        await SendAsync();
    }

    /// <summary>They are not games. <see cref="AskAgainAsync"/> brings one back.</summary>
    public async Task RejectAsync(IReadOnlyList<Guid> games)
    {
        foreach (var id in games)
        {
            _parts.State.Update(id, game =>
                game.Status == LocalGameStatus.ToValidate ? game with { Status = LocalGameStatus.Skipped } : game);
        }

        await SaveAsync();
    }

    /// <summary>Lets the person choose again about a game that was not wanted, or adds again one that was removed.</summary>
    public async Task AskAgainAsync(Guid id)
    {
        var isRemoved = Games.Any(game => game.Id == id && game.IsRemoved);
        if (Games.FirstOrDefault(game => game.Id == id && game.IsRemoved) is { } wanted)
        {
            _parts.State.Forget(removed => removed.Same().Has(wanted));
        }

        _parts.State.Update(id, game => game.Status != LocalGameStatus.Skipped ? game : game with
        {
            IsRemoved = false,
            // A folder that was never validated still waits for that.
            Status = game is { IsRemoved: true, Store: GameStore.Folder, IsValidated: false } ? LocalGameStatus.ToValidate
                : game.IsRemoved ? LocalGameStatus.Waiting
                : game is { Store: GameStore.Folder, IsValidated: false, IsDecided: false } ? LocalGameStatus.ToValidate
                : LocalGameStatus.ToConfirm,
        });
        await SaveAsync();
        if (isRemoved)
        {
            // Not awaited: without a connection it waits for the next try.
            RunApart(SendAsync);
        }
    }

    /// <summary>
    /// The site removed a game at the request of the person: this PC stops counting it, and nothing adds it again by itself.
    /// </summary>
    public async Task ForgetGameAsync(int gameId)
    {
        _parts.Outbox.DropChanges(gameId);
        var same = new SameGames { SteamTellsApart = true };
        // The link can have ended between the answer of the site and this.
        var listed = (Library.Library?.Games ?? _lastListed)?.FirstOrDefault(game => game.Id == gameId);
        if (listed is not null)
        {
            same.Add(listed.Title, catalogId: listed.CatalogId);
        }

        var entries = Games.Where(game => game.GameId == gameId).ToList();
        foreach (var game in entries)
        {
            same.Add(game.Title, game.IsProgram, game.SteamAppId, game.Heroic);
        }

        // One brought from Epic is only known by the hours of the stores.
        var brought = _parts.State.Stores.Brought.Where(game => game.GameId == gameId).ToList();
        foreach (var game in brought)
        {
            same.Add(game.Title, heroic: new HeroicGame(HeroicRunner.Legendary, game.AppName));
        }

        // What still waits to be sent has no game of the library yet, and would bring it back.
        var removed = Games.Where(game => game.GameId == gameId
            || (game is { GameId: null, Status: LocalGameStatus.Waiting or LocalGameStatus.ToConfirm or LocalGameStatus.ToValidate }
                && same.Has(game)));
        var gone = removed.ToList();
        // Also what is only installed later, or in another store, is known by this.
        _parts.State.Remember(new RemovedGame(
            [.. gone.Select(game => game.Title).Concat(brought.Select(game => game.Title))
                .Prepend(listed?.Title).OfType<string>().Distinct()],
            listed?.CatalogId ?? gone.Select(game => game.CatalogId).FirstOrDefault(id => id is not null),
            [.. gone.Select(game => game.SteamAppId).OfType<int>().Distinct()],
            [.. gone.Select(game => game.Heroic).OfType<HeroicGame>()
                .Concat(brought.Select(game => new HeroicGame(HeroicRunner.Legendary, game.AppName))).Distinct()]));
        foreach (var id in gone.Select(game => game.Id))
        {
            // Marked first, so that nothing puts it back in the queue.
            _parts.State.Update(id, game => game.Removed());
            await Task.Run(() => Background.Forget(id));
        }

        // What is kept of the stores is forgotten with the account.
        if (IsLinked)
        {
            Stores.Removed(gameId);
        }

        Library.Remove(gameId);
        await SaveAsync();
        Library.Invalidate();
    }

    /// <summary>
    /// The person put these games in the library again: their entries of this PC that were marked as removed are no
    /// longer, and count again.
    /// </summary>
    /// <param name="added">
    /// The game that was added, when it is known: the entries become of it. Otherwise they are sent, and the site says
    /// which one each is.
    /// </param>
    internal async Task RestoreRemovedAsync(SameGames same, SiteGame? added = null)
    {
        var forgotten = _parts.State.Forget(same.Has);
        foreach (var removed in forgotten)
        {
            // The entries of the stores can have other titles than the one that was added.
            same.Add(removed);
        }

        var restored = Games.Where(game => game.IsRemoved && same.Has(game)).Select(game => game.Id).ToList();
        if (restored.Count == 0)
        {
            if (forgotten.Count > 0)
            {
                await SaveAsync();
            }

            return;
        }

        foreach (var id in restored)
        {
            _parts.State.Update(id, game => !game.IsRemoved ? game : game with
            {
                IsRemoved = false,
                // A folder that was never validated still waits for that.
                Status = game is { Store: GameStore.Folder, IsValidated: false } ? LocalGameStatus.ToValidate
                    : added is null ? LocalGameStatus.Waiting
                    : LocalGameStatus.InLibrary,
                GameId = game is { Store: GameStore.Folder, IsValidated: false } ? null : added?.Id,
                IsNew = added is null || game is { Store: GameStore.Folder, IsValidated: false } ? null : true,
            });
        }

        await SaveAsync();
        // Not awaited: without a connection it waits for the next try.
        RunApart(added is null ? SendAsync : Background.SendAsync);
        Stores.Request();
    }

    /// <summary>A save that the person sent by hand: the background does not send the same content again.</summary>
    public async Task NoteSaveSentAsync(int gameId, string hash)
    {
        foreach (var id in Games.Where(game => game.GameId == gameId).Select(game => game.Id).ToList())
        {
            _parts.State.Update(id, game => game with { SaveHash = hash, SaveSentAt = Clock.GetUtcNow(), SaveRefusal = null });
            await Task.Run(() => _parts.Outbox.DropSent(id, hash));
        }

        await SaveAsync();
    }

    /// <summary>What stopped it, or null when the PC is no longer linked.</summary>
    public async Task<ApiFailure?> UnlinkAsync()
    {
        try
        {
            await Task.Run(() => _server.UnlinkAsync(_closing.Token));
        }
        catch (ApiException exception)
        {
            _parts.Log.Write("Session.Unlink", exception);
            return exception.Kind;
        }

        // While the account is still here: the file of the game does not stay changed.
        await PutGameFilesBackAsync();
        EndLink();
        // The person was told how much was still to be sent.
        await Task.Run(Background.Clear);
        await ForgetKeyAsync();
        return null;
    }

    /// <summary>The game folders of Minecraft, read now.</summary>
    public Task<IReadOnlyList<MinecraftFolder>> MinecraftFoldersAsync() =>
        Task.Run(() => _parts.Minecraft?.Current() ?? []);

    /// <summary>The worlds in them, read now.</summary>
    public Task<IReadOnlyList<MinecraftWorld>> MinecraftWorldsAsync() => Task.Run(() =>
        _parts.Minecraft is { } folders ? new MinecraftWorlds(folders, _parts.Log).Find() : []);

    /// <summary>Where new copies go. Null goes back to the folder of the app. The copies already made stay.</summary>
    public async Task<CopyFolderAnswer> SetCopiesFolderAsync(string? path)
    {
        if (path is not null && await Task.Run(() => Copies.CheckFolder(path)) is var answer and not CopyFolderAnswer.Kept)
        {
            return answer;
        }

        await ChangeSettingsAsync(settings => settings with
        {
            CopiesFolder = path,
            // So that their copies are found again if the index is lost.
            UsedCopyFolders =
            [
                .. (settings.UsedCopyFolders ?? []).Append(settings.CopiesFolder).Append(path).OfType<string>()
                    .Distinct(RealPath.Comparer),
            ],
        });
        _ = Copies.Retry();
        return CopyFolderAnswer.Kept;
    }

    /// <summary>How many copies of each world or save, and the most space for all. Used from the next copy on.</summary>
    public async Task SetCopyLimitsAsync(int perItem, int maxGb)
    {
        await ChangeSettingsAsync(settings => settings with
        {
            CopiesPerItem = Math.Max(1, perItem), CopiesMaxGb = Math.Max(1, maxGb),
        });
        _ = Copies.Retry();
    }

    public void SetLanguage(string language) => RunApart(() => ChangeSettingsAsync(settings => settings with { Language = language }));

    public void SetNotices(bool isOn) => RunApart(() => ChangeSettingsAsync(settings => settings with { NoticesOff = !isOn }));

    public Task SetAutostartAskedAsync() => ChangeSettingsAsync(settings => settings with { AutostartAsked = true });

    public Task SetKnownVersionAsync(string version) => ChangeSettingsAsync(settings => settings with { KnownVersion = version });

    public Task SetUpdatingToAsync(string? version) => ChangeSettingsAsync(settings => settings with { UpdatingTo = version });

    public Task SetLastUpdateCheckAsync() => ChangeSettingsAsync(settings => settings with { LastUpdateCheck = Clock.GetUtcNow() });

    public Task SetTrayNoticeShownAsync() => ChangeSettingsAsync(settings => settings with { TrayNoticeShown = true });

    public Task<string?> GetCoverAsync(string url) => GetImageAsync(_parts.GetCover, url);

    public Task<string?> GetIconAsync(string url) => GetImageAsync(_parts.GetIcon, url);

    /// <summary>Opens a game of the library, or the library.</summary>
    public Task<bool> OpenSiteAsync(int? gameId = null) => OpenPageAsync(gameId is null ? "/library" : $"/library/{gameId}");

    public Task<bool> OpenProfileAsync() => OpenPageAsync("/profile");

    // Only for the account of now: the images are deleted when it leaves, and none may come after that.
    private Task<string?> GetImageAsync(Func<string, CancellationToken, Task<string?>> get, string url)
    {
        var link = _link.Token;
        return IsLinked ? Task.Run(() => get(url, link), link) : Task.FromResult<string?>(null);
    }

    private async Task<bool> OpenPageAsync(string path)
    {
        try
        {
            await _parts.OpenBrowser(new Uri($"{Settings.Address}{path}"));
            return true;
        }
        catch (IOException exception)
        {
            _parts.Log.Write("Session.Browser", exception);
            return false;
        }
    }

    public void Report(SessionProblem problem)
    {
        Problem = problem;
        Notify();
    }

    public void DismissProblem()
    {
        Problem = null;
        Notify();
    }

    /// <summary>Cancels everything that is running.</summary>
    public void Dispose()
    {
        if (!_closing.IsCancellationRequested)
        {
            _closing.Cancel();
            RocketLeague.Dispose();
            Background.Dispose();
            _server.Dispose();
        }
    }

    private static SearchPlace AsPlace(string folder) => new(folder, PlaceKind.Folder);

    private static HashSet<string> DisksOf(IEnumerable<SearchPlace> places) =>
        places.Where(place => place.Kind != PlaceKind.Folder).Select(place => place.Root).ToHashSet(RealPath.Comparer);

    private IServerLink Connect() => _parts.Connect(Settings.Address, async page =>
    {
        try
        {
            await _parts.OpenBrowser(page);
        }
        catch (IOException)
        {
            _parts.OnUi(() =>
            {
                BrowserFailed = true;
                Notify();
            });
            throw;
        }
    });

    private async Task<PairingOutcome> LinkAsync(string pcName, Action<PairingCode> show, CancellationToken cancellationToken)
    {
        BrowserFailed = false;
        // Before the new key exists, so that nothing from an earlier link can go with it.
        Background.Hold();
        PairingOutcome outcome;
        try
        {
            outcome = await Task.Run(
                () => _server.PairAsync(pcName, code => _parts.OnUi(() => show(code)), cancellationToken), cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The list is only stored after the key, so the PC is linked and it is the disk that failed.
            _parts.Log.Write("Session.Pair", exception);
            Problem = SessionProblem.Storage;
            outcome = PairingOutcome.Linked;
        }

        if (outcome == PairingOutcome.Linked)
        {
            // It can be another account.
            ForgetAccount();
            BeginLink();
            _hasNewLink = true;
            Notify();
        }

        return outcome;
    }

    private async Task FindUnpluggedAsync(CancellationToken cancellationToken)
    {
        var connected = DisksOf(await Task.Run(_parts.Places.Current, cancellationToken));
        Places = [.. Places.Select(place => place.Place.Kind == PlaceKind.Disk && !connected.Contains(place.Place.Root)
            ? place with { Status = PlaceStatus.Unplugged }
            : place)];
        // So that they are searched when they come back.
        _knownDisks.IntersectWith(connected);
    }

    private void Follow(SearchProgress progress)
    {
        Places = [.. Places.Select(place => place.Place == progress.Place
            ? place with { Status = progress.Done ? PlaceStatus.Done : PlaceStatus.Searching, Games = AsKept(progress.Games) }
            : place)];
        Found = AsKept(progress.All);
        Notify();
    }

    /// <summary>
    /// The search does not know which folders the person refused, so a shortcut that it joined to one of them by the folder
    /// is shown apart, as it is kept. One with the title of the folder stays, as that is the same game.
    /// </summary>
    private IReadOnlyList<FoundGame> AsKept(IReadOnlyList<FoundGame> found)
    {
        var refused = Games.Where(game => game is { Status: LocalGameStatus.Skipped, IsRemoved: false, IsProgram: false })
            .Select(game => game.Path)
            .ToHashSet(RealPath.Comparer);
        return [.. found.SelectMany(IEnumerable<FoundGame> (game) =>
        {
            if (game.IsProgram || game.Shortcuts.Count == 0 || !refused.Contains(game.Path))
            {
                return [game];
            }

            var title = GameTitle.Key(game.Title, isProgram: false);
            var apart = game.Shortcuts.Where(shortcut => GameTitle.Key(shortcut.Title, isProgram: true) != title).ToList();
            return apart.Count == 0 ? [game] : [game with { Shortcut = null, Shortcuts = [] }, .. apart];
        })];
    }

    private async Task DeliverAsync(Func<CancellationToken, Task<ImportSummary>> send)
    {
        _retry?.Cancel();
        _retry = null;
        var link = _link.Token;
        var wasFailing = Failure is not null;
        _sending++;
        Notify();
        try
        {
            var summary = await Task.Run(() => send(link), link);
            Failure = summary.Failure;
            // Games added, or the connection is back.
            if (summary.New + summary.Existing > 0 || (wasFailing && summary.Failure is null))
            {
                Library.Invalidate();
            }

            if (summary.New + summary.Existing > 0)
            {
                Stores.Request();
            }

            switch (summary.Failure)
            {
                case ApiFailure.Unauthorized:
                    LoseLink();
                    break;
                case ApiFailure.Offline or ApiFailure.Limited or ApiFailure.Server:
                    if (IsWaking)
                    {
                        // Sent when the server answers, or at the normal pace after two minutes.
                        break;
                    }

                    var wait = _delay.Next();
                    var asked = summary.RetryAfter > wait ? summary.RetryAfter.Value : wait;
                    RunApart(() => SendLaterAsync(asked < LongestWait ? asked : LongestWait));
                    break;
                default:
                    _delay.Reset();
                    // Games just added can have sessions waiting for them.
                    RunApart(Background.SendAsync);
                    break;
            }
        }
        catch (OperationCanceledException) when (link.IsCancellationRequested)
        {
            // The app is closing or the PC was unlinked. What was not sent stays waiting.
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _parts.Log.Write("Session.Send", exception);
            Problem = SessionProblem.Storage;
        }
        finally
        {
            _sending--;
            Notify();
        }
    }

    // The waking ended: what waits goes now. Without an answer, each part goes back to its own pace.
    private void Resume(bool answered)
    {
        if (!IsLinked || _closing.IsCancellationRequested)
        {
            return;
        }

        if (answered)
        {
            Stores.Resume();
            Records.Request();
        }

        if (Library.Failure is not null || Library.GameFailure is not null)
        {
            Library.Invalidate();
        }

        RunApart(SendAsync);
        RunApart(Background.SendAsync);
    }

    private async Task SendLaterAsync(TimeSpan wait)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(_link.Token);
        _retry?.Cancel();
        _retry = stop;
        try
        {
            await Task.Delay(wait, _parts.Clock, stop.Token);
        }
        catch (OperationCanceledException)
        {
            return;
        }
        finally
        {
            if (_retry == stop)
            {
                _retry = null;
            }
        }

        await SendAsync();
    }

    private async Task CheckAndSendAsync()
    {
        try
        {
            await Task.Run(() => _server.CheckAsync(_link.Token), _link.Token);
        }
        catch (ApiException exception)
        {
            _parts.Log.Write("Session.Check", exception);
            if (exception.Kind == ApiFailure.Unauthorized)
            {
                LoseLink();
                await ForgetKeyAsync();
                return;
            }
        }

        await SendAsync();
        await Background.SendAsync();
    }

    private async Task WatchDisksAsync()
    {
        while (true)
        {
            await Task.Delay(DiskInterval, _parts.Clock, _closing.Token);
            if (Work != SessionWork.None)
            {
                continue;
            }

            var connected = DisksOf(await Task.Run(_parts.Places.Current));
            _knownDisks.IntersectWith(connected);
            if (!IsLinked || Work != SessionWork.None)
            {
                continue;
            }

            if (_hasNewLink)
            {
                // Who has just linked is asked whether to search.
                _hasNewLink = false;
                _knownDisks.UnionWith(connected);
            }

            // Before the first search, the person was not told yet what is sent. When the app opens no disk is known, so
            // it also finds what changed while it was closed.
            if (Settings.HasSearched && !connected.IsSubsetOf(_knownDisks))
            {
                await SearchAsync();
            }
        }
    }

    private void BeginLink()
    {
        _link = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        IsLinked = true;
        Failure = null;
        Background.Activate(_link.Token);
        RunApart(Background.RunAsync);
        Library.Activate(_link.Token);
        RunApart(Library.RefreshAsync);
        Stores.Activate(_link.Token);
        Records.Activate(_link.Token);
        Records.Request();
    }

    // The site no longer takes the key with which something was read. A link made meanwhile has another.
    private async Task RefuseKeyAsync(CancellationToken link)
    {
        if (IsLinked && link == _link.Token)
        {
            LoseLink();
            await ForgetKeyAsync();
        }
    }

    private void LoseLink()
    {
        if (IsLinked)
        {
            EndLink();
            Background.Hold();
            LinkLost?.Invoke();
        }
    }

    private void EndLink()
    {
        _lastListed = Library.Library?.Games;
        IsLinked = false;
        Failure = null;
        // Also when the site ended the link.
        RunApart(PutGameFilesBackAsync);
        _delay.Reset();
        _link.Cancel();
        ForgetAccount();
        Notify();
    }

    // What was read of the account does not stay for who comes next.
    private void ForgetAccount()
    {
        if (!(Library.Clear() & _parts.ClearImages()))
        {
            Report(SessionProblem.Storage);
        }

        Stores.Forget();
        if (_parts.State.ForgetStores())
        {
            RunApart(SaveAsync);
        }
    }

    private async Task PutGameFilesBackAsync()
    {
        if (await RocketLeague.DisableAsync() != RocketLeagueAnswer.Done)
        {
            Report(SessionProblem.GameFile);
        }
    }

    /// <returns>False when it could not be written, and then the one of before stays.</returns>
    private async Task<bool> SaveRocketLeagueAsync(RocketLeagueSettings settings, bool isSaid = true)
    {
        var before = _parts.State.Settings.RocketLeague;
        _parts.State.Settings = _parts.State.Settings with { RocketLeague = settings };
        Notify();
        try
        {
            await Task.Run(_parts.State.Save);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _parts.Log.Write("Session.Save", exception);
            _parts.State.Settings = _parts.State.Settings with { RocketLeague = before };
            if (isSaid)
            {
                Report(SessionProblem.Storage);
            }

            return false;
        }
    }

    private async Task ForgetKeyAsync()
    {
        try
        {
            await Task.Run(_server.ForgetKeyAsync);
        }
        catch (KeyStoreException exception)
        {
            _parts.Log.Write("Session.Key", exception);
            Report(SessionProblem.Key);
        }
    }

    private async Task ChangeSettingsAsync(Func<AppSettings, AppSettings> change)
    {
        _parts.State.Settings = change(_parts.State.Settings);
        await SaveAsync();
    }

    private async Task SaveAsync()
    {
        Notify();
        try
        {
            await Task.Run(_parts.State.Save);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _parts.Log.Write("Session.Save", exception);
            Report(SessionProblem.Storage);
        }
    }

    /// <summary>Starts work that nobody waits for. Its errors are noted and shown.</summary>
    private async void RunApart(Func<Task> work)
    {
        try
        {
            await work();
        }
        catch (OperationCanceledException) when (_closing.IsCancellationRequested || _link.IsCancellationRequested)
        {
            // The app is closing or the PC was unlinked.
        }
        catch (Exception exception)
        {
            _parts.Log.Write("Session", exception);
            Report(SessionProblem.Unexpected);
        }
    }

    private void Notify() => _parts.OnUi(() => Changed?.Invoke());

    private sealed class Progress(AppSession session, CancellationTokenSource search) : IProgress<SearchProgress>
    {
        public void Report(SearchProgress value) => session._parts.OnUi(() =>
        {
            if (session._search == search && session.Work == SessionWork.Searching)
            {
                session.Follow(value);
            }
        });
    }
}
