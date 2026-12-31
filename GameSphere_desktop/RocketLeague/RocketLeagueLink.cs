using GameSphere_desktop.Sync;

namespace GameSphere_desktop.RocketLeague;

/// <param name="Enabled">The person turned the link to the game on.</param>
/// <param name="PlayerId">Who the person said to be. It never leaves this PC.</param>
/// <param name="Changes">What was changed in files of the game, to put it back.</param>
public sealed record RocketLeagueSettings(bool Enabled, string? PlayerId, IReadOnlyList<ConfigChange> Changes);

public enum RocketLeagueState
{
    Off,
    On,
    /// <summary>The line of the game could not be put back. It is tried again on its own.</summary>
    Broken,
}

public enum RocketLeagueAnswer
{
    Done,
    GameRunning,
    NotFound,
    /// <summary>The file cannot be read or written.</summary>
    Failed,
}

/// <param name="Games">The Rocket League of this PC that are in the library.</param>
/// <param name="Folders">Where a game keeps things outside its folder.</param>
/// <param name="Accounts">The accounts of the person for a game, as <see cref="MatchTracker.Account"/> writes them.</param>
/// <param name="CanRead">The PC is linked and not paused.</param>
public sealed record RocketLeagueParts(
    Func<RocketLeagueSettings?> Settings, Func<RocketLeagueSettings, Task> Save, Func<IReadOnlyList<LocalGame>> Games,
    Func<LocalGame, IEnumerable<string>> Folders, Func<LocalGame, IEnumerable<string>> Accounts, Func<bool> CanRead,
    Action<Guid, MatchResult> Finished, string Backups, TimeProvider Clock, IErrorLog Log)
{
    /// <summary>The games that are open right now, also while paused. Without it, what the last look saw.</summary>
    public Func<Task<IReadOnlySet<Guid>>>? OpenNow { get; init; }

    /// <summary>Runs in the thread where <see cref="Save"/> can be called.</summary>
    public Action<Action> OnUi { get; init; } = work => work();

    /// <summary>Runs the work on the disk of putting the line back, away from the thread of the window.</summary>
    public Func<Action, Task> Apart { get; init; } = Task.Run;

    /// <summary>As <see cref="Save"/>, without saying again that it failed.</summary>
    public Func<RocketLeagueSettings, Task>? SaveQuietly { get; init; }
}

/// <summary>
/// Turns the link to the game on and off, reads it while it is open, and puts the line back after an update of the game.
/// </summary>
public sealed class RocketLeagueLink(RocketLeagueParts parts) : IDisposable
{
    private static readonly TimeSpan FirstRetry = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongestRetry = TimeSpan.FromMinutes(5);
    // Only to hand results over: the disk is never used while it is held.
    private readonly Lock _gate = new();
    // One look at a time.
    private readonly Lock _looking = new();
    // Turning on, turning off and putting the line back never write at the same time.
    private readonly SemaphoreSlim _writing = new(1, 1);
    // The files of the game as the last look saw them.
    private readonly Dictionary<string, SeenFile> _seen = [];
    // Those that were put back, to wait longer when the line is lost again soon.
    private readonly Dictionary<string, Rewrite> _rewrites = [];
    // Where those files are, found again when the one of the game changes or the game closes.
    private readonly Dictionary<Guid, (string Path, FileStamp? Stamp, List<string> Files)> _places = [];
    // Null unless the last write failed.
    private long? _failedAt;
    private TimeSpan _retry;
    // The open game has sent something, so it has the line.
    private bool _isReceiving;
    // Some file that counts has the line.
    private bool _hasLine;
    // Grows when what a look is reading is no longer good.
    private int _epoch;
    private bool _isSaveFailing;
    private bool _wasOpen;
    // Those that ended while it could not be given, as in a pause.
    private readonly List<(Guid Game, MatchResult Match)> _held = [];
    private CancellationTokenSource? _stop;
    private Task _reading = Task.CompletedTask;
    // The same until the link is turned off, so that a question and a match stay when the reading starts again.
    private MatchTracker? _tracker;
    // Grows when the link is turned off. What an earlier reading still finds is left out.
    private int _turn;
    private Guid _game;
    private bool _isRunning;

    /// <summary>The state or the question of who the person is changed. It can come from any thread.</summary>
    public event Action? Changed;

    public RocketLeagueState State { get; private set; } =
        parts.Settings()?.Enabled == true ? RocketLeagueState.On : RocketLeagueState.Off;

    /// <summary>The players to ask the person about, only in memory.</summary>
    public IReadOnlyList<MatchPlayer> Candidates => _tracker?.Unknown ?? [];

    /// <summary>One look at which games are open.</summary>
    public void Look(IReadOnlySet<Guid> open)
    {
        if (parts.Settings() is { Enabled: true })
        {
            GiveHeld();
        }

        List<string> off;
        lock (_looking)
        {
            off = LookAt(open);
        }

        // Never with the game open.
        if (off.Count > 0 && !_isRunning)
        {
            parts.OnUi(() => _ = PutBackAsync(off));
        }
    }

    private List<string> LookAt(IReadOnlySet<Guid> open)
    {
        var games = parts.Games();
        var game = games.FirstOrDefault(found => open.Contains(found.Id));
        var isWatched = parts.Settings() is { Enabled: true } && parts.CanRead();
        (bool, bool, bool) before;
        int epoch;
        lock (_gate)
        {
            before = Said;
            epoch = _epoch;
            _isRunning = game is not null;
            _isReceiving &= _isRunning;
            _hasLine &= _isRunning;
            if (!isWatched)
            {
                _seen.Clear();
            }

            if (game is null || !isWatched)
            {
                Stop();
            }
        }

        if (_wasOpen && game is null)
        {
            // The game can have made new files.
            _places.Clear();
        }

        _wasOpen = game is not null;
        var off = isWatched ? Watch(games, epoch) : [];
        if (isWatched && game is not null)
        {
            Read(game, epoch);
        }

        if (before != Said)
        {
            Changed?.Invoke();
        }

        return off;
    }

    private void Read(LocalGame game, int epoch)
    {
        lock (_gate)
        {
            if (_stop is not null)
            {
                return;
            }
        }

        var port = StatsConfig.DefaultPort;
        var hasLine = false;
        // The file of the person wins over the one of the game.
        foreach (var file in ConfigFiles(game).Where(File.Exists))
        {
            Try(() =>
            {
                if (StatsConfig.Counts(file))
                {
                    port = StatsConfig.PortOf(file, port);
                    hasLine |= StatsConfig.IsStillOn(file);
                }
            });
        }

        lock (_gate)
        {
            // Paused or turned off while the files were read.
            if (epoch != _epoch || _stop is not null)
            {
                return;
            }

            _hasLine = hasLine;
            _game = game.Id;
            if (_tracker is null)
            {
                _tracker = new MatchTracker(parts.Clock);
                _tracker.Asked += () => Changed?.Invoke();
                _tracker.Received += OnReceived;
            }

            _stop = new CancellationTokenSource();
            var (id, tracker, turn, token, previous) = (game.Id, _tracker, _turn, _stop.Token, _reading);
            // Read once, unless none was found. Who the person said to be is read each time.
            IReadOnlyList<string>? accounts = null;
            IReadOnlyCollection<string> Mine()
            {
                var found = accounts ?? [.. parts.Accounts(game)];
                accounts = found.Count > 0 ? found : null;
                return [.. found.Append(parts.Settings()?.PlayerId).OfType<string>().Distinct()];
            }

            _reading = Task.Run(async () =>
            {
                // Only one reading at a time uses the tracker.
                await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                await StatsReader.RunAsync(port, tracker, Mine, (match, _) => Give(turn, id, match), parts.Clock, token);
            });
        }
    }

    private void OnReceived()
    {
        (bool, bool, bool) before;
        bool isNew;
        lock (_gate)
        {
            before = Said;
            // Not what a reading that was stopped still had.
            _isReceiving |= _stop is not null;
            isNew = before != Said;
        }

        if (isNew)
        {
            Changed?.Invoke();
        }
    }

    // Only the date and the size are looked at. A file is read when they changed and then stayed the same in two looks,
    // as an update can be writing it.
    private List<string> Watch(IReadOnlyList<LocalGame> games, int epoch)
    {
        var files = games.SelectMany(Places).Distinct().ToList();
        Dictionary<string, SeenFile> last;
        lock (_gate)
        {
            last = new(_seen);
        }

        var now = new Dictionary<string, SeenFile>();
        foreach (var file in files)
        {
            // Of a disk or a folder that is not there: waited for.
            if (FileStamp.Of(file) is not { } stamp)
            {
                continue;
            }

            now[file] = !last.TryGetValue(file, out var seen) || seen.Stamp != stamp ? new SeenFile(stamp, false, null)
                : seen.IsRead ? seen
                : new SeenFile(stamp, true, ReadLine(file));
        }

        var isFixed = false;
        List<string> off;
        lock (_gate)
        {
            if (epoch != _epoch)
            {
                return [];
            }

            _seen.Clear();
            foreach (var (file, seen) in now)
            {
                _seen.Add(file, seen);
                Follow(file, seen.Line);
            }

            if (now.Values.All(seen => seen.IsRead))
            {
                _hasLine = now.Values.Any(seen => seen.Line == Line.On);
                isFixed = now.Values.All(seen => seen.Line is Line.On or Line.NotCounting);
            }

            var isDue = _failedAt is not { } failed || parts.Clock.GetElapsedTime(failed) >= _retry;
            // Also those that could not be read, so that it is said.
            off = isDue
                ? [.. now.Where(found => found.Value is { IsRead: true, Line: null }
                    || (found.Value.Line == Line.Off && IsDue(found.Key))).Select(found => found.Key)]
                : [];
        }

        if (isFixed && State == RocketLeagueState.Broken)
        {
            Succeeded();
        }

        return off;
    }

    private Line? ReadLine(string file)
    {
        Line? line = null;
        Try(() => line = !StatsConfig.Counts(file) ? Line.NotCounting : StatsConfig.IsStillOn(file) ? Line.On : Line.Off);
        return line;
    }

    // The count of a file that was put back only ends when the line stays.
    private void Follow(string file, Line? line)
    {
        if (!_rewrites.TryGetValue(file, out var rewrite))
        {
            return;
        }

        if (line == Line.Off && !rewrite.IsLost)
        {
            if (parts.Clock.GetElapsedTime(rewrite.At) >= LongestRetry)
            {
                _rewrites.Remove(file);
            }
            else
            {
                _rewrites[file] = rewrite with { IsLost = true };
            }
        }
        else if (line == Line.On && rewrite.IsLost)
        {
            // Back by other means: it stays from now.
            _rewrites[file] = rewrite with { At = parts.Clock.GetTimestamp(), IsLost = false };
        }
    }

    private bool IsDue(string file) =>
        !_rewrites.TryGetValue(file, out var rewrite) || parts.Clock.GetElapsedTime(rewrite.At) >= rewrite.Wait;

    private static TimeSpan Longer(TimeSpan? wait) =>
        wait is not { } last ? FirstRetry : last * 2 < LongestRetry ? last * 2 : LongestRetry;

    private List<string> Places(LocalGame game)
    {
        var stamp = FileStamp.Of(DefaultIni(game));
        if (!_places.TryGetValue(game.Id, out var found) || found.Path != game.Path || found.Stamp != stamp)
        {
            _places[game.Id] = found = (game.Path, stamp, [.. ConfigFiles(game)]);
        }

        return found.Files;
    }

    private async Task PutBackAsync(IReadOnlyList<string> files)
    {
        // Being turned on or off: the next look sees what is left.
        if (!await _writing.WaitAsync(0))
        {
            return;
        }

        try
        {
            // Read now: the game can have opened since the look.
            if (!await CanPutBackAsync())
            {
                return;
            }

            var isFailed = false;
            var planned = new List<ConfigChange>();
            await parts.Apart(() =>
            {
                foreach (var file in files.Where(IsAsSeen))
                {
                    isFailed |= !Try(() =>
                    {
                        if (IsOff(file) && StatsConfig.Plan(file) is { } change)
                        {
                            planned.Add(change);
                        }
                        else
                        {
                            Forget(file);
                        }
                    });
                }
            });

            if (planned.Count > 0)
            {
                if (parts.Settings() is not { Enabled: true } settings)
                {
                    return;
                }

                // The value of before is now the one of the new file. Written down first, as when it is turned on.
                List<ConfigChange> changes =
                    [.. settings.Changes.Where(kept => planned.All(change => change.Path != kept.Path)), .. planned];
                var save = _isSaveFailing ? parts.SaveQuietly ?? parts.Save : parts.Save;
                _isSaveFailing = !await TrySaveAsync(settings with { Changes = changes }, save);
                if (_isSaveFailing)
                {
                    isFailed = true;
                }
                // Looked at again, as the game can have opened while it was saved.
                else if (await CanPutBackAsync())
                {
                    await parts.Apart(() =>
                    {
                        foreach (var file in planned.Select(change => change.Path).Where(IsAsSeen))
                        {
                            if (Try(() => StatsConfig.Enable(file, parts.Backups)))
                            {
                                Remember(file);
                                Forget(file);
                            }
                            else
                            {
                                isFailed |= Directory.Exists(Path.GetDirectoryName(file));
                            }
                        }
                    });
                }
            }

            var before = State;
            if (isFailed)
            {
                _retry = Longer(_failedAt is null ? null : _retry);
                _failedAt = parts.Clock.GetTimestamp();
                State = RocketLeagueState.Broken;
            }
            else
            {
                Succeeded();
            }

            if (before != State)
            {
                Changed?.Invoke();
            }
        }
        catch (Exception exception)
        {
            // Not awaited by who starts it. Only the kind, as the message can have the name of the person.
            parts.Log.Write("RocketLeague.File", new IOException($"The line could not be put back: {exception.GetType().Name}."));
        }
        finally
        {
            _writing.Release();
        }
    }

    private async Task<bool> CanPutBackAsync()
    {
        await CheckRunningAsync();
        return !_isRunning && parts.CanRead() && parts.Settings() is { Enabled: true };
    }

    private void Remember(string file)
    {
        lock (_gate)
        {
            TimeSpan? last = _rewrites.TryGetValue(file, out var rewrite) ? rewrite.Wait : null;
            _rewrites[file] = new Rewrite(parts.Clock.GetTimestamp(), Longer(last), false);
        }
    }

    private void Succeeded()
    {
        _failedAt = null;
        if (State == RocketLeagueState.Broken)
        {
            State = RocketLeagueState.On;
            Changed?.Invoke();
        }
    }

    // It did not change since the look, and is still there.
    private bool IsAsSeen(string file)
    {
        var stamp = FileStamp.Of(file);
        lock (_gate)
        {
            return _seen.TryGetValue(file, out var seen) && stamp == seen.Stamp;
        }
    }

    // It has the line, or does not need it.
    private void Forget(string file)
    {
        lock (_gate)
        {
            _seen.Remove(file);
            _epoch++;
        }
    }

    private static bool IsOff(string file) => StatsConfig.Counts(file) && !StatsConfig.IsStillOn(file);

    /// <summary>Looks at the programs now, for when the looks are stopped.</summary>
    public async Task CheckRunningAsync()
    {
        if (parts.OpenNow is not { } openNow)
        {
            return;
        }

        var open = await openNow();
        var isRunning = parts.Games().Any(game => open.Contains(game.Id));
        if (isRunning != _isRunning)
        {
            _isRunning = isRunning;
            Changed?.Invoke();
        }
    }

    /// <summary>Only with the game closed. The caller tells the person first what will change.</summary>
    public async Task<RocketLeagueAnswer> EnableAsync()
    {
        await CheckRunningAsync();
        if (_isRunning)
        {
            return RocketLeagueAnswer.GameRunning;
        }

        await _writing.WaitAsync();
        try
        {
            return await TurnOnAsync();
        }
        finally
        {
            _writing.Release();
        }
    }

    private async Task<RocketLeagueAnswer> TurnOnAsync()
    {
        var files = parts.Games().SelectMany(game => ConfigFiles(game).Where(File.Exists)).Distinct().ToList();
        var before = parts.Settings();
        var changes = before?.Changes.ToList() ?? [];
        var planned = new List<ConfigChange>();
        var counted = 0;
        foreach (var file in files)
        {
            if (!Try(() =>
            {
                if (StatsConfig.Counts(file))
                {
                    counted++;
                    if (StatsConfig.Plan(file) is { } change)
                    {
                        planned.Add(change);
                    }
                }
            }))
            {
                return RocketLeagueAnswer.Failed;
            }
        }

        if (counted == 0)
        {
            return RocketLeagueAnswer.NotFound;
        }

        // Written down first, so that it can be put back even if the app ends in the middle. A file that is off again
        // has a new value of before.
        changes.RemoveAll(found => planned.Any(change => change.Path == found.Path));
        changes.AddRange(planned);
        if (!await TrySaveAsync(new RocketLeagueSettings(false, before?.PlayerId, changes)))
        {
            return RocketLeagueAnswer.Failed;
        }

        foreach (var change in planned)
        {
            if (!Try(() => StatsConfig.Enable(change.Path, parts.Backups)))
            {
                await TrySaveAsync(new RocketLeagueSettings(true, before?.PlayerId, changes));
                await TurnOffAsync();
                return RocketLeagueAnswer.Failed;
            }
        }

        await parts.Save(new RocketLeagueSettings(true, before?.PlayerId, changes));
        lock (_gate)
        {
            _seen.Clear();
            _rewrites.Clear();
            _epoch++;
        }

        (_failedAt, _isSaveFailing) = (null, false);
        State = RocketLeagueState.On;
        Changed?.Invoke();
        return RocketLeagueAnswer.Done;
    }

    /// <summary>Puts back what a turning on that did not end had changed.</summary>
    public Task RecoverAsync() =>
        parts.Settings() is { Enabled: false, Changes.Count: > 0 } ? DisableAsync() : Task.CompletedTask;

    public bool IsRunning => _isRunning;

    /// <summary>The line is missing from the open game, so matches count from the next time it opens.</summary>
    public bool IsForNextTime
    {
        get
        {
            lock (_gate)
            {
                return _isRunning && !_isReceiving && State == RocketLeagueState.On && _seen.Values.Any(seen => seen.Line == Line.Off);
            }
        }
    }

    /// <summary>The open game has the line: it sends, or some file that counts has it.</summary>
    public bool HasLine
    {
        get
        {
            lock (_gate)
            {
                return _isReceiving || _hasLine;
            }
        }
    }

    private (bool, bool, bool) Said => (_isRunning, IsForNextTime, HasLine);

    /// <summary>The person was chosen by hand.</summary>
    public bool CanForget => parts.Settings()?.PlayerId is not null;

    /// <summary>There are lines of files of the game still to be put back.</summary>
    public bool HasChanges => parts.Settings() is { Changes.Count: > 0 };

    /// <summary>"This is not me": asked again after the next match.</summary>
    public async Task ForgetPlayerAsync()
    {
        if (parts.Settings() is { } settings)
        {
            await TrySaveAsync(settings with { PlayerId = null });
            Changed?.Invoke();
        }
    }

    /// <summary>Puts back the lines that were changed. The question and the match that waited are forgotten.</summary>
    public async Task<RocketLeagueAnswer> DisableAsync()
    {
        await _writing.WaitAsync();
        try
        {
            return await TurnOffAsync();
        }
        finally
        {
            _writing.Release();
        }
    }

    private async Task<RocketLeagueAnswer> TurnOffAsync()
    {
        lock (_gate)
        {
            Stop();
            _tracker = null;
            _turn++;
            _held.Clear();
            _seen.Clear();
            _rewrites.Clear();
            _epoch++;
        }

        (_failedAt, _isSaveFailing) = (null, false);
        if (parts.Settings() is not { } settings || (!settings.Enabled && settings.Changes.Count == 0))
        {
            return RocketLeagueAnswer.Done;
        }

        var left = settings.Changes.Where(change => File.Exists(change.Path)
            ? !Try(() => StatsConfig.Restore(change))
            // Without its folder, as of a disk that is not connected, it is kept for later.
            : !Directory.Exists(Path.GetDirectoryName(change.Path))).ToList();
        var isSaved = await TrySaveAsync(settings with { Enabled = false, Changes = left });
        State = RocketLeagueState.Off;
        Changed?.Invoke();
        return isSaved && left.Count == 0 ? RocketLeagueAnswer.Done : RocketLeagueAnswer.Failed;
    }

    /// <summary>The person said who they are, or closed the question with null.</summary>
    public async Task ChooseAsync(string? playerId)
    {
        // Saved first: when it fails, the question stays to be answered again.
        if (playerId is not null && parts.Settings() is { } settings)
        {
            await parts.Save(settings with { PlayerId = playerId });
        }

        Give(_turn, _game, _tracker?.Choose(playerId));
        Changed?.Invoke();
    }

    /// <summary>Stops reading, as when the app is paused.</summary>
    public void Pause()
    {
        lock (_gate)
        {
            Stop();
            // Looked at twice again after it, before anything is written.
            _seen.Clear();
            _epoch++;
            _isReceiving = false;
        }
    }

    public void Dispose() => Pause();

    private void Give(int turn, Guid game, MatchResult? match)
    {
        lock (_gate)
        {
            if (match is null || turn != _turn)
            {
                return;
            }

            _held.Add((game, match));
        }

        GiveHeld();
    }

    private void GiveHeld()
    {
        (Guid Game, MatchResult Match)[] ready;
        lock (_gate)
        {
            if (_held.Count == 0 || !parts.CanRead())
            {
                return;
            }

            ready = [.. _held];
            _held.Clear();
        }

        foreach (var (game, match) in ready)
        {
            parts.Finished(game, match);
        }
    }

    private async Task<bool> TrySaveAsync(RocketLeagueSettings settings, Func<RocketLeagueSettings, Task>? save = null)
    {
        try
        {
            await (save ?? parts.Save)(settings);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Whoever saves says why.
            return false;
        }
    }

    private void Stop()
    {
        _stop?.Cancel();
        _stop?.Dispose();
        _stop = null;
    }

    private static string DefaultIni(LocalGame game) => Path.Combine(game.Path, "TAGame", "Config", "DefaultStatsAPI.ini");

    private IEnumerable<string> ConfigFiles(LocalGame game) => parts.Folders(game)
        .SelectMany(folder => new[] { folder, Path.Combine(folder, "Documents", "My Games", "Rocket League") })
        .Select(folder => Path.Combine(folder, "TAGame", "Config", "TAStatsAPI.ini"))
        .Prepend(DefaultIni(game));

    private bool Try(Action work)
    {
        try
        {
            work();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Only the kind: the message can have the path, and so the name of the person.
            parts.Log.Write("RocketLeague.File", new IOException($"A file of the game could not be used: {exception.GetType().Name}."));
            return false;
        }
    }

    private readonly record struct FileStamp(DateTime Written, long Size)
    {
        /// <returns>Null when the file is not there.</returns>
        public static FileStamp? Of(string path)
        {
            try
            {
                var file = new FileInfo(path);
                return file.Exists ? new FileStamp(file.LastWriteTimeUtc, file.Length) : null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    private enum Line
    {
        NotCounting,
        Off,
        On,
    }

    /// <param name="Line">Null when it was not read, or could not be.</param>
    private sealed record SeenFile(FileStamp Stamp, bool IsRead, Line? Line);

    /// <param name="At">When the line was put back, or came back.</param>
    /// <param name="Wait">How long until it can be put back again.</param>
    /// <param name="IsLost">It was seen without the line since.</param>
    private sealed record Rewrite(long At, TimeSpan Wait, bool IsLost);
}
