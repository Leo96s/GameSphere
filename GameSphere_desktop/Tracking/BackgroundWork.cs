using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tracking;

/// <summary>A game that is being followed.</summary>
/// <param name="Game">The <see cref="LocalGame.Id"/>.</param>
public sealed record PlayingGame(Guid Game, DateTimeOffset StartedAt, int Minutes);

/// <summary>A question about which file is the save of a game.</summary>
public sealed record SaveQuestion(Guid Game, IReadOnlyList<SaveCandidate> Candidates);

/// <summary>What one session added, to tell the person once.</summary>
public sealed record SessionSummary(Guid Game, int Minutes, IReadOnlyList<UnlockedAchievement> Achievements)
{
    /// <summary>The hours of the game in the site, in minutes, when it said them.</summary>
    public int? GameMinutes { get; init; }

    public int Xp => Achievements.Sum(achievement => achievement.Xp);
}

/// <summary>What of one game still waits to be sent.</summary>
/// <param name="Saves">How many copies of saves.</param>
/// <param name="IsHeld">From an earlier link.</param>
/// <param name="Since">When the oldest of it happened.</param>
public sealed record PendingGame(Guid Game, int Minutes, int Saves, bool IsHeld, DateTimeOffset Since);

public enum SaveAnswer
{
    Kept,
    /// <summary>A link, or a file whose type or size a save cannot have.</summary>
    NotAllowed,
    Unreadable,
}

/// <summary>
/// Follows the games that are open and, when one closes, sends its time and its save. Can be used from any thread; its
/// events run in the thread of the window.
/// </summary>
public sealed class BackgroundWork : IDisposable
{
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SendEvery = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan CompareEvery = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan StillFor = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan LongestSettle = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan LongestWait = TimeSpan.FromMinutes(15);

    private readonly IRunningPrograms _programs;
    private readonly Outbox _outbox;
    private readonly LocalState _state;
    private readonly TimeProvider _clock;
    private readonly IErrorLog _log;
    private readonly Action<Action> _onUi;
    private readonly Func<CancellationToken, Task<SendSummary>> _send;
    private readonly Action _lost;
    private readonly GameRecogniser _recogniser = new();
    private readonly GameWatcher _watcher;
    private readonly SaveFinder _finder;
    private readonly SaveKeeper _keeper;
    private readonly RetryDelay _delay = new();
    private readonly CancellationTokenSource _closing = new();
    private readonly Lock _gate = new();
    // What each open or just closed game had when it opened.
    private readonly Dictionary<Guid, Before> _before = [];
    // Chosen while the game was open, so it goes when it closes.
    private readonly HashSet<Guid> _sendOnClose = [];
    private readonly Dictionary<Guid, int> _recorded = [];
    private IReadOnlyList<WatchedSession> _open = [];
    // Null while the PC is not linked.
    private CancellationToken? _link;
    private CancellationTokenSource? _retry;
    // Changes when a link ends, so that what was read before is not sent to another account.
    private int _generation;
    // Changes when the person unlinks here, so that a copy still being written is not kept.
    private int _cleared;
    private long _lastSend;
    private int _busy;
    private volatile bool _isPaused;

    /// <param name="send">Sends the queue to the server of now.</param>
    /// <param name="lost">The server no longer accepts this PC.</param>
    public BackgroundWork(
        IRunningPrograms programs, ISaveFolders folders, Outbox outbox, LocalState state, TimeProvider clock, IErrorLog log,
        Action<Action> onUi, Func<CancellationToken, Task<SendSummary>> send, Action lost)
    {
        (_programs, _outbox, _state, _clock, _log, _onUi, _send, _lost) = (programs, outbox, state, clock, log, onUi, send, lost);
        _watcher = new GameWatcher(clock);
        _finder = new SaveFinder(folders, log);
        _keeper = new SaveKeeper(_finder);
    }

    public event Action? Changed;

    /// <summary>Once for each session, after it closed and the server answered.</summary>
    public event Action<SessionSummary>? SessionSent;

    /// <summary>Only for a game that had no question waiting.</summary>
    public event Action<Guid>? QuestionAsked;

    /// <summary>The server accepted a session or a save.</summary>
    public event Action? Delivered;

    /// <summary>A game was closed, after its session was queued.</summary>
    public event Action<Guid>? Closed;

    public bool IsPaused => _isPaused;

    /// <summary>Ends when the files of the games that opened are noted.</summary>
    public Task Registered
    {
        get
        {
            lock (_gate)
            {
                return Task.WhenAll(_before.Values.Select(before => before.Registration.Files));
            }
        }
    }

    public IReadOnlyList<PlayingGame> Playing
    {
        get
        {
            lock (_gate)
            {
                return [.. _open.Select(session => new PlayingGame(session.Game, session.StartedAt, session.Minutes))];
            }
        }
    }

    /// <summary>The last session, the chosen save and the refusals of each game are in <see cref="LocalGame"/>.</summary>
    public IReadOnlyList<SaveQuestion> Questions =>
        [.. _state.Games.Where(game => game.SaveQuestion is not null).Select(game => new SaveQuestion(game.Id, game.SaveQuestion!))];

    /// <summary>How many sessions and saves of each game are still to be sent, the held ones included.</summary>
    public IReadOnlyDictionary<Guid, int> Queued =>
        _outbox.Sessions.Where(session => session.Minutes > session.SentMinutes).Select(session => session.Game)
            .Concat(_outbox.Saves.Select(save => save.Game))
            .GroupBy(game => game)
            .ToDictionary(group => group.Key, group => group.Count());

    /// <summary>The same as <see cref="Queued"/>, with what it is.</summary>
    public IReadOnlyList<PendingGame> Pending =>
    [
        .. _outbox.Sessions.Where(session => session.Minutes > session.SentMinutes)
            .Select(session => new PendingGame(
                session.Game, session.Minutes - Math.Max(0, session.SentMinutes), 0, session.IsHeld, session.StartedAt))
            .Concat(_outbox.Saves.Select(save => new PendingGame(save.Game, 0, 1, save.IsHeld, save.TakenAt)))
            .GroupBy(item => (item.Game, item.IsHeld))
            .Select(group => new PendingGame(
                group.Key.Game, group.Sum(item => item.Minutes), group.Sum(item => item.Saves), group.Key.IsHeld,
                group.Min(item => item.Since))),
    ];

    /// <summary>The closed games whose save is still being looked for.</summary>
    public IReadOnlySet<Guid> Checking
    {
        get
        {
            lock (_gate)
            {
                return _before.Where(before => before.Value.Settling is not null).Select(before => before.Key).ToHashSet();
            }
        }
    }

    /// <summary>What stopped the last sending, or null when it went to the end.</summary>
    public ApiFailure? Failure { get; private set; }

    /// <summary>Each session and save that waits.</summary>
    public IReadOnlyList<QueuedItem> Items => _outbox.Items;

    public bool HasArrived(Guid id) => _outbox.HasArrived(id);

    /// <summary>What would be lost by unlinking now.</summary>
    public int PendingCount => _outbox.PendingCount;

    /// <summary>What waits from an earlier link, until <see cref="SendHeldAsync"/> or <see cref="DeleteHeld"/>.</summary>
    public int HeldCount => _outbox.HeldCount;

    /// <summary>A save is being looked for, or something is being sent.</summary>
    public bool IsBusy => Volatile.Read(ref _busy) > 0;

    /// <summary>The PC is linked until <paramref name="link"/> is cancelled.</summary>
    public void Activate(CancellationToken link)
    {
        lock (_gate)
        {
            _link = link;
            _lastSend = _clock.GetTimestamp();
            _delay.Reset();
        }
    }

    /// <summary>Looks at the programs every few seconds, while the PC is linked.</summary>
    public async Task RunAsync()
    {
        if (Link() is not { } link)
        {
            return;
        }

        using var stop = CancellationTokenSource.CreateLinkedTokenSource(link, _closing.Token);
        try
        {
            while (true)
            {
                try
                {
                    await Task.Run(TickAsync, stop.Token);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    // One bad look must not end all the others.
                    _log.Write("Background.Tick", exception);
                }

                await Task.Delay(LookEvery, _clock, stop.Token);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested)
        {
            // The app is closing or the PC was unlinked.
        }
    }

    /// <summary>One look at the programs.</summary>
    public Task TickAsync()
    {
        Tick();
        return Task.CompletedTask;
    }

    private void Tick()
    {
        if (Link() is not { } link || _isPaused)
        {
            return;
        }

        var seen = _recogniser.OpenGames(_programs.Current(), _state.Games);
        WatchResult result;
        lock (_gate)
        {
            if (link.IsCancellationRequested || _isPaused || _link != link)
            {
                return;
            }

            result = _watcher.Look(seen);
            _open = result.Open;
            foreach (var session in result.Opened)
            {
                Opened(session);
            }
        }

        var isChanged = result.Opened.Count > 0 || result.Closed.Count > 0;
        lock (_gate)
        {
            if (_link != link)
            {
                return;
            }

            foreach (var session in result.Open.Where(session => _open.Any(open => open.Key == session.Key)))
            {
                if (session.Minutes > 0 && _recorded.GetValueOrDefault(session.Key) != session.Minutes)
                {
                    _recorded[session.Key] = session.Minutes;
                    _outbox.Record(session.Key, session.Game, session.StartedAt, session.Minutes, isOpen: true);
                    isChanged = true;
                }
            }

            foreach (var session in result.Closed)
            {
                Close(session, readsSave: true);
            }
        }

        // A wait that was cancelled can still be here for a moment, and it sends nothing.
        var isWaiting = _retry is { IsCancellationRequested: false };
        var isDue = !isWaiting && _clock.GetElapsedTime(_lastSend) >= SendEvery && HasSomethingToSend();
        if (result.Closed.Count > 0 || isDue)
        {
            // Not awaited, so that a slow server does not stop the looks.
            _ = SendAsync();
        }

        if (isChanged)
        {
            Notify();
        }

        foreach (var session in result.Closed)
        {
            _onUi(() => Closed?.Invoke(session.Game));
        }
    }

    /// <summary>Nothing is followed until <see cref="Resume"/>. The open sessions end, without reading saves.</summary>
    public void Pause()
    {
        lock (_gate)
        {
            _isPaused = true;
            CancelRegistrations();
            foreach (var session in CloseAll())
            {
                Close(session, readsSave: false);
            }
        }

        _ = SendAsync();
        Notify();
    }

    public void Resume()
    {
        _isPaused = false;
        Notify();
    }

    /// <summary>Answers the question about a game, or changes what was decided before.</summary>
    /// <param name="refused">Told why the file is not kept.</param>
    public async Task<SaveAnswer> AnswerAsync(Guid game, SaveChoice choice, Action<SaveFlaw>? refused = null)
    {
        var (answer, flaw) = await Task.Run(() => Answer(game, choice));
        if (answer != SaveAnswer.Kept)
        {
            refused?.Invoke(flaw);
        }

        if (answer == SaveAnswer.Kept)
        {
            Notify();
            _ = SendAsync();
        }

        return answer;
    }

    public Task<ApiFailure?> SendHeldAsync()
    {
        _outbox.Release();
        Notify();
        return SendAsync();
    }

    public void DeleteHeld()
    {
        _outbox.DropHeld();
        Notify();
    }

    /// <summary>Sends what can be sent now, and tries again later when the server does not answer.</summary>
    /// <returns>What stopped this sending, or null when it went to the end.</returns>
    public async Task<ApiFailure?> SendAsync()
    {
        if (Link() is not { } link)
        {
            return null;
        }

        Interlocked.Increment(ref _busy);
        try
        {
            _retry?.Cancel();
            _retry = null;
            _lastSend = _clock.GetTimestamp();
            if (!HasSomethingToSend())
            {
                Failure = null;
                return null;
            }

            var summary = await Task.Run(() => _send(link), link);
            Failure = summary.Failure;
            if (summary.Delivered)
            {
                _onUi(() => Delivered?.Invoke());
            }

            switch (summary.Failure)
            {
                case ApiFailure.Unauthorized:
                    // Only the link that was refused: a new one can exist by then.
                    _onUi(() =>
                    {
                        if (!link.IsCancellationRequested)
                        {
                            _lost();
                        }
                    });
                    break;
                case ApiFailure.Offline or ApiFailure.Limited or ApiFailure.Server:
                    var wait = _delay.Next();
                    var asked = summary.RetryAfter > wait ? summary.RetryAfter.Value : wait;
                    _ = SendLaterAsync(asked < LongestWait ? asked : LongestWait, link);
                    break;
                default:
                    _delay.Reset();
                    break;
            }

            return summary.Failure;
        }
        catch (OperationCanceledException) when (link.IsCancellationRequested)
        {
            // What was not sent stays waiting.
        }
        catch (Exception exception)
        {
            _log.Write("Background.Send", exception);
        }
        finally
        {
            TellReports();
            Interlocked.Decrement(ref _busy);
            Notify();
        }

        return null;
    }

    /// <summary>The site unlinked this PC, or it is about to be linked again: what waits is kept and held.</summary>
    public void Hold()
    {
        lock (_gate)
        {
            _generation++;
            CancelRegistrations();
            foreach (var session in CloseAll())
            {
                Close(session, readsSave: false);
            }

            _link = null;
            Failure = null;
            _outbox.Hold();
        }

        Notify();
    }

    /// <summary>A game that left the library: its open session ends and nothing of it stays in the queue.</summary>
    public void Forget(Guid game)
    {
        lock (_gate)
        {
            _watcher.Drop(game);
            _open = [.. _open.Where(session => session.Game != game)];
            if (_before.Remove(game, out var before))
            {
                before.Registration.Stop.Cancel();
                before.Settling?.Cancel();
            }

            _sendOnClose.Remove(game);
            _outbox.DropGame(game);
        }

        Notify();
    }

    /// <summary>The person unlinked this PC: the queue and the copies are deleted.</summary>
    public void Clear()
    {
        lock (_gate)
        {
            _generation++;
            _cleared++;
            _link = null;
            Failure = null;
            CloseAll();
            CancelRegistrations();
            foreach (var before in _before.Values)
            {
                before.Settling?.Cancel();
            }

            _before.Clear();
            _sendOnClose.Clear();
            _outbox.Clear();
            foreach (var game in _state.Games.Where(game => game.SaveQuestion is not null))
            {
                _state.Update(game.Id, found => found with { SaveQuestion = null });
            }

            SaveState();
        }

        Notify();
    }

    public void Dispose()
    {
        _closing.Cancel();
        _retry?.Cancel();
    }

    private CancellationToken? Link()
    {
        lock (_gate)
        {
            return _link is { IsCancellationRequested: false } link && !_closing.IsCancellationRequested ? link : null;
        }
    }

    private LocalGame? Game(Guid id) => _state.Games.FirstOrDefault(game => game.Id == id);

    // Always inside the gate. The files are noted apart, so that the looks do not wait for them.
    private void Opened(WatchedSession session)
    {
        if (_before.TryGetValue(session.Game, out var earlier))
        {
            // Opened again before its save was read: what changed is read when it closes now.
            if (earlier.Settling is { } settling)
            {
                settling.Cancel();
                _outbox.AwaitSave(earlier.Session, session.Game, false);
            }

            if (!earlier.Registration.Stop.IsCancellationRequested)
            {
                _before[session.Game] = new Before(earlier.Registration, session.Key);
                return;
            }
        }

        if (Game(session.Game) is not { } game)
        {
            return;
        }

        var registration = new Registration(CancellationTokenSource.CreateLinkedTokenSource(_closing.Token));
        var token = registration.Stop.Token;
        registration.Files = Task.Run(() => Register(game, registration, token), CancellationToken.None);
        _before[session.Game] = new Before(registration, session.Key);
    }

    /// <returns>Null when it was cancelled or failed.</returns>
    private FolderSnapshot? Register(LocalGame game, Registration registration, CancellationToken cancellationToken)
    {
        try
        {
            var snapshot = _finder.Snapshot(game, cancellationToken);
            // A file chosen meanwhile is followed too.
            if (Game(game.Id)?.SaveChoice is { Kind: SaveChoiceKind.File, Path: { } chosen } && chosen != game.SaveChoice?.Path)
            {
                _finder.AddNextTo(snapshot, chosen);
            }

            // Closed before all was noted: what changed in the session cannot be told apart.
            if (!_recogniser.OpenGames(_programs.Current(), _state.Games).Contains(game.Id))
            {
                registration.IsLate = true;
            }

            cancellationToken.ThrowIfCancellationRequested();
            return snapshot;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception exception)
        {
            _log.Write("Background.Files", exception);
            return null;
        }
    }

    // Always inside the gate.
    private void CancelRegistrations()
    {
        foreach (var registration in _before.Values.Select(before => before.Registration).Where(found => !found.Files.IsCompleted))
        {
            registration.Stop.Cancel();
        }
    }

    private IReadOnlyList<WatchedSession> CloseAll()
    {
        var closed = _watcher.CloseAll();
        _open = [];
        return closed;
    }

    // Always inside the gate.
    private void Close(WatchedSession session, bool readsSave)
    {
        _recorded.Remove(session.Key);
        if (_before.TryGetValue(session.Game, out var noted) && !noted.Registration.Files.IsCompleted)
        {
            noted.Registration.IsLate = true;
        }

        var game = Game(session.Game);
        var waits = readsSave && game is { Status: not LocalGameStatus.Skipped, SaveChoice: not { Kind: SaveChoiceKind.None } }
            && _before.ContainsKey(session.Game);
        if (session.Minutes > 0)
        {
            // Told that it waits before it is closed, so that it is not reported without its save.
            _outbox.Record(session.Key, session.Game, session.StartedAt, session.Minutes, isOpen: true);
            _outbox.AwaitSave(session.Key, session.Game, waits);
            _outbox.Record(session.Key, session.Game, session.StartedAt, session.Minutes, isOpen: false);
            _state.Update(session.Game, found => found with
            {
                LastSession = new LastSession(session.StartedAt, session.Minutes) { Key = session.Key },
            });
            SaveState();
        }

        if (!waits)
        {
            noted?.Registration.Stop.Cancel();
            _before.Remove(session.Game);
            _sendOnClose.Remove(session.Game);
            return;
        }

        var before = _before[session.Game];
        before.Settling = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        var (token, generation) = (before.Settling.Token, _generation);
        Interlocked.Increment(ref _busy);
        _ = Task.Run(() => SettleAsync(session.Game, before, generation, token));
    }

    /// <summary>Waits until the game stops writing, and decides what to do with its save.</summary>
    private async Task SettleAsync(Guid game, Before before, int generation, CancellationToken cancellationToken)
    {
        try
        {
            if (await before.Registration.Files.WaitAsync(cancellationToken) is { } files
                && await WaitUntilStillAsync(game, cancellationToken) is { } after)
            {
                Apply(game, before, files, after, generation, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Opened again, unlinked here, or the app is closing.
        }
        catch (Exception exception)
        {
            _log.Write("Background.Save", exception);
        }
        finally
        {
            var isDone = false;
            lock (_gate)
            {
                if (!cancellationToken.IsCancellationRequested && _before.GetValueOrDefault(game) == before)
                {
                    _before.Remove(game);
                    _sendOnClose.Remove(game);
                    _outbox.AwaitSave(before.Session, game, false);
                    isDone = true;
                }
            }

            if (isDone)
            {
                _ = SendAsync();
                TellReports();
            }

            Interlocked.Decrement(ref _busy);
            Notify();
        }
    }

    /// <returns>Null when it did not stop changing in time.</returns>
    private async Task<FolderSnapshot?> WaitUntilStillAsync(Guid id, CancellationToken cancellationToken)
    {
        if (Game(id) is not { } game)
        {
            return null;
        }

        var start = _clock.GetTimestamp();
        var (last, stillSince) = (_finder.Snapshot(game), start);
        while (_clock.GetElapsedTime(start) < LongestSettle)
        {
            await Task.Delay(CompareEvery, _clock, cancellationToken);
            var now = _finder.Snapshot(Game(id) ?? game);
            if (!now.IsSameAs(last))
            {
                (last, stillSince) = (now, _clock.GetTimestamp());
            }
            else if (_clock.GetElapsedTime(stillSince) >= StillFor)
            {
                return now;
            }
        }

        return null;
    }

    private void Apply(
        Guid id, Before before, FolderSnapshot files, FolderSnapshot after, int generation, CancellationToken cancellationToken)
    {
        if (Game(id) is not { Status: not LocalGameStatus.Skipped } game)
        {
            return;
        }

        var isLate = before.Registration.IsLate;
        var decision = _keeper.Decide(game, files, after, canSend: !isLate);
        bool isChosenNow;
        lock (_gate)
        {
            isChosenNow = _sendOnClose.Contains(id);
        }

        if (isChosenNow && decision is { Action: not SaveAction.Send, Flaw: SaveFlaw.None }
            && game.SaveChoice is { Kind: SaveChoiceKind.File, Path: { } chosen })
        {
            decision = new SaveDecision(SaveAction.Send, chosen);
        }

        if (decision.Action == SaveAction.Ask)
        {
            Ask(id, decision.Candidates!, cancellationToken);
            return;
        }

        if (decision is not { Action: SaveAction.Send, Path: { } path })
        {
            var isUnchanged = !isLate && decision.Flaw == SaveFlaw.None && game.SaveChoice is { Kind: SaveChoiceKind.File };
            Note(id, before.Session, decision.Flaw, isUnchanged, cancellationToken);
            return;
        }

        byte[]? content;
        SaveFlaw flaw;
        try
        {
            content = SaveRules.Read(path, out flaw);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write("Background.Save", exception);
            (content, flaw) = (null, SaveFlaw.Unreadable);
        }

        if (content is null)
        {
            // It became unreadable since it was seen, so only the person can tell.
            if (game.SaveChoice is null && flaw == SaveFlaw.Unreadable && decision.Candidates is { } candidates)
            {
                Ask(id, [.. candidates.Select(found => found with { IsUnreadable = true })], cancellationToken);
            }
            else if (flaw is SaveFlaw.TooLarge or SaveFlaw.Unreadable or SaveFlaw.Changing)
            {
                Note(id, before.Session, flaw, false, cancellationToken);
            }

            return;
        }

        lock (_gate)
        {
            if (!IsWanted(id, cancellationToken))
            {
                return;
            }
        }

        // Written outside the gate, because a save can be large.
        var copy = _outbox.WriteCopy(content);
        lock (_gate)
        {
            // Read again, because the person can have answered in the meantime.
            if (!IsWanted(id, cancellationToken))
            {
                _outbox.Discard(copy);
                return;
            }

            _outbox.QueueSave(id, Path.GetFileName(path), copy, _clock.GetUtcNow(), before.Session, Game(id)!.SaveHash,
                isHeld: generation != _generation);
            _state.Update(id, found => found with
            {
                SaveChoice = found.SaveChoice ?? new SaveChoice(SaveChoiceKind.File, path),
                SaveQuestion = null,
                SaveProblem = SaveFlaw.None,
            });
            SaveState();
        }
    }

    // Always inside the gate.
    private bool IsWanted(Guid id, CancellationToken cancellationToken) => !cancellationToken.IsCancellationRequested
        && Game(id) is { Status: not LocalGameStatus.Skipped, SaveChoice: not { Kind: SaveChoiceKind.None } };

    /// <summary>What the game page says when the chosen save is not sent.</summary>
    private void Note(Guid id, Guid session, SaveFlaw problem, bool isUnchanged, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (cancellationToken.IsCancellationRequested || Game(id) is not { } game)
            {
                return;
            }

            var last = isUnchanged && game.LastSession is { } found && found.Key == session
                ? found with { IsSaveUnchanged = true }
                : game.LastSession;
            if (game.SaveProblem != problem || last != game.LastSession)
            {
                _state.Update(id, current => current with { SaveProblem = problem, LastSession = last });
                SaveState();
            }
        }
    }

    private void Ask(Guid id, IReadOnlyList<SaveCandidate> candidates, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (cancellationToken.IsCancellationRequested || Game(id) is not { SaveChoice: null } game)
            {
                return;
            }

            _state.Update(id, found => found with { SaveQuestion = candidates });
            SaveState();
            if (game.SaveQuestion is null)
            {
                _onUi(() => QuestionAsked?.Invoke(id));
            }
        }
    }

    private (SaveAnswer, SaveFlaw) Answer(Guid id, SaveChoice choice)
    {
        if (choice.Kind == SaveChoiceKind.None)
        {
            lock (_gate)
            {
                _outbox.DropSaves(id);
                _sendOnClose.Remove(id);
                StopSettling(id);
                Keep(id, new SaveChoice(SaveChoiceKind.None, null));
            }

            return (SaveAnswer.Kept, SaveFlaw.None);
        }

        string path;
        byte[] content;
        int cleared, generation;
        lock (_gate)
        {
            (cleared, generation) = (_cleared, _generation);
        }

        SaveCopy copy;
        try
        {
            var file = new FileInfo(choice.Path!);
            // A link to the file is refused; the folders on the way are followed once, now that the person chose.
            if (file.LinkTarget is not null)
            {
                return (SaveAnswer.NotAllowed, SaveFlaw.Link);
            }

            if (!file.Exists)
            {
                return (SaveAnswer.Unreadable, SaveFlaw.Missing);
            }

            path = RealPath.Of(file.FullName);
            if (SaveRules.IsIgnoredType(path))
            {
                return (SaveAnswer.NotAllowed, SaveFlaw.Type);
            }

            if (SaveRules.Read(path, out var flaw) is not { } read)
            {
                return (SaveAnswer.NotAllowed, flaw);
            }

            content = read;
            copy = _outbox.WriteCopy(content);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _log.Write("Background.Answer", exception);
            return (SaveAnswer.Unreadable, SaveFlaw.Unreadable);
        }

        lock (_gate)
        {
            // Nothing of a game that was not validated is kept to be sent.
            if (Game(id) is not { Status: not LocalGameStatus.ToValidate } game)
            {
                _outbox.Discard(copy);
                return (SaveAnswer.Unreadable, SaveFlaw.Unreadable);
            }

            Keep(id, new SaveChoice(SaveChoiceKind.File, path));
            if (_open.Any(session => session.Game == id))
            {
                // Saves are not read while the game is open.
                _outbox.Discard(copy);
                _sendOnClose.Add(id);
                if (_before.TryGetValue(id, out var before) && before.Registration.Files is { IsCompletedSuccessfully: true, Result: { } files })
                {
                    _finder.AddNextTo(files, path);
                }

                return (SaveAnswer.Kept, SaveFlaw.None);
            }

            // What the person chose wins over what was still being read.
            StopSettling(id);
            if (cleared != _cleared)
            {
                _outbox.Discard(copy);
            }
            else
            {
                _outbox.QueueSave(id, Path.GetFileName(path), copy, _clock.GetUtcNow(), null, game.SaveHash,
                    isHeld: _link is null || generation != _generation);
            }
        }

        return (SaveAnswer.Kept, SaveFlaw.None);
    }

    // Always inside the gate.
    private void StopSettling(Guid id)
    {
        if (_before.TryGetValue(id, out var before) && before.Settling is { } settling)
        {
            settling.Cancel();
            _before.Remove(id);
            _outbox.AwaitSave(before.Session, id, false);
        }
    }

    private void Keep(Guid id, SaveChoice choice)
    {
        _state.Update(id, game => game with
        {
            SaveChoice = choice,
            SaveQuestion = null,
            SaveRefusal = null,
            SaveProblem = SaveFlaw.None,
        });
        SaveState();
    }

    private bool HasSomethingToSend()
    {
        // A game still to be added waits; a skipped one only needs to leave the queue.
        var ready = _state.Games.Where(game => game.GameId is not null || game.Status is LocalGameStatus.Skipped or LocalGameStatus.ToValidate)
            .Select(game => game.Id)
            .ToHashSet();
        return _outbox.Sessions.Any(session => !session.IsHeld && session.Minutes > session.SentMinutes && ready.Contains(session.Game))
            || _outbox.Saves.Any(save => !save.IsHeld && ready.Contains(save.Game));
    }

    private async Task SendLaterAsync(TimeSpan wait, CancellationToken link)
    {
        var stop = CancellationTokenSource.CreateLinkedTokenSource(link, _closing.Token);
        _retry?.Cancel();
        _retry = stop;
        var isDue = false;
        try
        {
            await Task.Delay(wait, _clock, stop.Token);
            isDue = true;
        }
        catch (OperationCanceledException)
        {
            // Another sending took its place, or the link ended.
        }

        if (_retry != stop)
        {
            return;
        }

        _retry = null;
        if (isDue)
        {
            await SendAsync();
        }
    }

    private void TellReports()
    {
        IReadOnlyList<SessionReport> reports;
        lock (_gate)
        {
            reports = _outbox.TakeReports();
        }

        foreach (var report in reports.Where(report => report.Minutes > 0 || report.Unlocked.Count > 0))
        {
            NoteWon(report);
            var summary = new SessionSummary(report.Game, report.Minutes, report.Unlocked) { GameMinutes = report.GameMinutes };
            _onUi(() => SessionSent?.Invoke(summary));
        }
    }

    // So that the game page can still say it after the app restarts.
    private void NoteWon(SessionReport report)
    {
        lock (_gate)
        {
            if (report.Unlocked.Count == 0 || Game(report.Game)?.LastSession is not { } last || last.Key != report.Session)
            {
                return;
            }

            var won = last with
            {
                Achievements = last.Achievements + report.Unlocked.Count,
                Xp = last.Xp + report.Unlocked.Sum(achievement => achievement.Xp),
            };
            _state.Update(report.Game, found => found with { LastSession = won });
            SaveState();
        }
    }

    private void SaveState()
    {
        try
        {
            _state.Save();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            _log.Write("Background.State", exception);
        }
    }

    private void Notify() => _onUi(() => Changed?.Invoke());

    private sealed class Before(Registration registration, Guid session)
    {
        public Registration Registration => registration;

        /// <summary>The <see cref="WatchedSession.Key"/>.</summary>
        public Guid Session => session;

        /// <summary>Set once the game closed.</summary>
        public CancellationTokenSource? Settling { get; set; }
    }

    /// <summary>The noting of the files that a game had when it opened.</summary>
    private sealed class Registration(CancellationTokenSource stop)
    {
        private volatile bool _isLate;

        public CancellationTokenSource Stop => stop;

        public Task<FolderSnapshot?> Files { get; set; } = null!;

        /// <summary>The game closed before the end of it.</summary>
        public bool IsLate
        {
            get => _isLate;
            set => _isLate = value;
        }
    }
}
