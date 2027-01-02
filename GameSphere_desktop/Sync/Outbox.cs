using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Storage;

namespace GameSphere_desktop.Sync;

/// <param name="Game">The <see cref="LocalGame.Id"/>.</param>
/// <param name="SentMinutes">What the server accepted, or -1 when it never heard of it.</param>
public sealed record PendingSession(Guid Key, Guid Game, DateTimeOffset StartedAt, int Minutes, int SentMinutes, bool IsOpen)
{
    /// <summary>From an earlier link, so only the person can send it.</summary>
    public bool IsHeld { get; init; }

    /// <summary>What the clock of this PC needed, the same in every report of the session. Null when not known yet.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? CorrectionTicks { get; init; }

    [JsonIgnore]
    public TimeSpan? Correction
    {
        get => CorrectionTicks is { } ticks ? new TimeSpan(ticks) : null;
        init => CorrectionTicks = value?.Ticks;
    }
}

/// <param name="Game">The <see cref="LocalGame.Id"/>.</param>
/// <param name="FileName">The name of the file, without folders.</param>
/// <param name="Copy">The name of the copy in the folder of the queue.</param>
/// <param name="Hash">The SHA-256 of the copy.</param>
public sealed record PendingSave(Guid Id, Guid Game, string FileName, string Copy, string Hash, DateTimeOffset TakenAt)
{
    /// <summary>The <see cref="PendingSession.Key"/> of the session after which it was taken.</summary>
    public Guid? Session { get; init; }

    /// <summary>The world of Minecraft it is of, each with a place of its own in the queue.</summary>
    public string? World { get; init; }

    public bool IsHeld { get; init; }

    /// <summary>It was sent and no answer came, so the server may have it.</summary>
    public bool MayHaveArrived { get; init; }

    /// <summary>The date of the file on the disk. Null for what an older version of the app queued.</summary>
    public DateTimeOffset? ModifiedAt { get; init; }
}

/// <param name="Game">The <see cref="LocalGame.Id"/>.</param>
public sealed record PendingMatch(Guid Game, MatchResult Result)
{
    public bool IsHeld { get; init; }
}

/// <summary>What one session, and the save after it, have won so far.</summary>
public sealed record SessionReport(Guid Session, Guid Game, int Minutes)
{
    /// <summary>The hours of the game in the site, when it said them.</summary>
    public int? GameMinutes { get; init; }

    public IReadOnlyList<UnlockedAchievement> Unlocked { get; init => field = value ?? []; } = [];

    /// <summary>The save of the session is still being looked for.</summary>
    public bool AwaitsSave { get; init; }
}

/// <summary>A copy of a save that was written and is not yet in the queue.</summary>
public sealed record SaveCopy(string Name, string Hash);

/// <summary>A session, a save or a match that is in the queue.</summary>
public sealed record QueuedItem(Guid Id, Guid Game, bool IsSave, bool IsHeld)
{
    /// <summary>The game of the site, of a change made by hand.</summary>
    public int? SiteGame { get; init; }
}

/// <summary>
/// The changes made by hand, the sessions and the copies of saves that are still to be sent, kept in <c>outbox.json</c>. Can be used from any
/// thread. Every change is written at once.
/// </summary>
public sealed class Outbox
{
    private const int Version = 1;
    private readonly Lock _gate = new();
    private readonly string _path;
    private readonly string _copies;
    private readonly IErrorLog _log;
    private readonly Action<string, byte[]> _write;
    private List<PendingSession> _sessions = [];
    private List<PendingSave> _saves = [];
    private List<SessionReport> _reports = [];
    private List<PendingMatch> _matches = [];
    // Replaced whole at each change, so that who reads it knows when it changed.
    private PendingChange[] _changes = [];
    private LostChange[] _lost = [];
    private readonly Dictionary<int, SemaphoreSlim> _turns = [];
    // Refused by the server, so that a game still open does not put them back.
    private readonly HashSet<Guid> _refused = [];
    // What left the queue because the server has it.
    private readonly HashSet<Guid> _arrived = [];
    // The changes that the site said no to, with its code.
    private readonly Dictionary<Guid, string?> _refusedChanges = [];
    private volatile bool _isUnwritten;

    /// <summary>What the clock of this PC needs, when the site already said its time.</summary>
    internal Func<TimeSpan?>? KnownCorrection { get; set; }

    /// <summary>The file does not have what is in memory, because it could not be written.</summary>
    public bool IsUnwritten => _isUnwritten;

    /// <summary>Tries again a write that failed.</summary>
    public void WriteAgain()
    {
        if (_isUnwritten)
        {
            Change(() => { });
        }
    }

    public bool IsRefused(Guid change, [MaybeNullWhen(false)] out ApiException refusal)
    {
        lock (_gate)
        {
            refusal = _refusedChanges.TryGetValue(change, out var code) ? new ApiException(ApiFailure.Rejected, code) : null;
            return refusal is not null;
        }
    }

    public void StampSession(Guid key, TimeSpan correction) => Change(() =>
        _sessions = [.. _sessions.Select(session => session.Key == key ? session with { Correction = correction } : session)]);

    /// <summary>
    /// Reads what was left. A corrupted file is set aside as <c>outbox.json.bad</c>, sessions that were open are closed
    /// with the minutes they had, and copies that nothing refers to are deleted.
    /// </summary>
    /// <param name="writeCopy">Writes the copy of a save, at a path, when it is not the usual way.</param>
    public Outbox(DataFolder folder, IErrorLog log, Action<string, byte[]>? writeCopy = null)
    {
        _write = writeCopy ?? ((path, content) => AtomicFile.Write(path, content));
        _path = folder.FilePath("outbox.json");
        _copies = folder.FilePath("saves-pending");
        _log = log;
        Load();
        DeleteOrphans();
        if (_sessions.Any(session => session.IsOpen) || _reports.Any(report => report.AwaitsSave))
        {
            Change(() =>
            {
                _sessions = [.. _sessions.Select(session => session with { IsOpen = false })];
                _reports = [.. _reports.Select(report => report with { AwaitsSave = false })];
                _sessions.RemoveAll(IsDone);
            });
        }
    }

    public IReadOnlyList<PendingSession> Sessions => Read(() => _sessions.ToArray());

    public IReadOnlyList<PendingSave> Saves => Read(() => _saves.ToArray());

    /// <summary>The same list until a change starts or stops waiting.</summary>
    public IReadOnlyList<PendingChange> Changes => Read(() => _changes);

    public IReadOnlyList<LostChange> Lost => Read(() => _lost);

    /// <summary>The changes that wait, or those that were lost, are others. From any thread.</summary>
    public event Action? ChangesChanged;

    /// <summary>The site took a change in a sending round, and this is the game it answered. From any thread.</summary>
    public event Action<SiteGame>? Answered;

    internal void Tell(SiteGame answer) => Answered?.Invoke(answer);

    /// <summary>How many things the site does not have, and since when. A game still open does not count.</summary>
    public (int Count, DateTimeOffset? Since) Waiting => Read(() =>
    {
        DateTimeOffset[] since =
        [
            .. _changes.Select(change => change.MadeAt),
            .. _sessions.Where(session => !session.IsOpen && session.Minutes > session.SentMinutes).Select(session => session.StartedAt),
            .. _saves.Select(save => save.TakenAt),
            .. _matches.Select(match => match.Result.EndedAt),
        ];
        return (since.Length, since.Length == 0 ? (DateTimeOffset?)null : since.Min());
    });

    /// <summary>Taken to send the changes of a game, and given back when disposed.</summary>
    internal async Task<IDisposable> TurnAsync(int gameId, CancellationToken cancellationToken)
    {
        SemaphoreSlim? turn;
        lock (_gate)
        {
            if (!_turns.TryGetValue(gameId, out turn))
            {
                _turns[gameId] = turn = new SemaphoreSlim(1);
            }
        }

        await turn.WaitAsync(cancellationToken).ConfigureAwait(false);
        return new Turn(turn);
    }

    /// <summary>Takes the place of the change of the same game and field that was waiting.</summary>
    /// <returns>False when the file could not be written. The change is then only in memory.</returns>
    public bool QueueChange(PendingChange made)
    {
        var stamped = made with { Correction = made.Correction ?? KnownCorrection?.Invoke() };
        ChangeWaiting(() => _changes =
        [
            .. _changes.Where(change => change.GameId != made.GameId || change.Field != made.Field || change.IsHeld), stamped,
        ]);
        return !IsUnwritten;
    }

    /// <summary>The site has it. A newer one, put in its place meanwhile, stays.</summary>
    public void ChangeDone(Guid id) => ChangeWaiting(() =>
    {
        if (_changes.Any(change => change.Id == id))
        {
            _arrived.Add(id);
            _changes = [.. _changes.Where(change => change.Id != id)];
        }
    });

    /// <summary>The site said no, so it leaves the queue.</summary>
    public void ChangeRefused(PendingChange refused, string? code, bool isTold) => ChangeWaiting(() =>
    {
        // Of a newer one that took its place, nothing is known yet.
        if (_changes.All(change => change.Id != refused.Id))
        {
            return;
        }

        _refusedChanges[refused.Id] = code;
        _changes = [.. _changes.Where(change => change.Id != refused.Id)];
        if (isTold)
        {
            _lost =
            [
                .. _lost.Where(lost => lost.GameId != refused.GameId || lost.Field != refused.Field),
                new LostChange(refused.GameId, refused.Title, refused.Field, code),
            ];
        }
    });

    /// <summary>Takes out the changes of a game: all of them, or those of the fields given.</summary>
    public void DropChanges(int gameId, bool keepsLost = false, params ChangeField[] fields) => ChangeWaiting(() =>
    {
        _changes = [.. _changes.Where(change => change.GameId != gameId || (fields.Length > 0 && !fields.Contains(change.Field)))];
        if (!keepsLost && fields.Length == 0)
        {
            _lost = [.. _lost.Where(lost => lost.GameId != gameId)];
        }
    });

    public void DismissLost() => ChangeWaiting(() => _lost = []);

    /// <summary>How many things the server does not have yet, the held ones included.</summary>
    public int PendingCount => Read(() => _sessions.Count(session => session.Minutes > session.SentMinutes) + _saves.Count + _matches.Count
        + _changes.Length);

    public int HeldCount => Read(() => _sessions.Count(session => session.IsHeld) + _saves.Count(save => save.IsHeld)
        + _matches.Count(match => match.IsHeld) + _changes.Count(change => change.IsHeld));

    public IReadOnlyList<QueuedItem> Items => Read(() => (QueuedItem[])
    [
        .. _sessions.Where(session => session.Minutes > session.SentMinutes)
            .Select(session => new QueuedItem(session.Key, session.Game, false, session.IsHeld)),
        .. _saves.Select(save => new QueuedItem(save.Id, save.Game, true, save.IsHeld)),
        .. _matches.Select(match => new QueuedItem(match.Result.Key, match.Game, false, match.IsHeld)),
        .. _changes.Select(change => new QueuedItem(change.Id, Guid.Empty, false, change.IsHeld) { SiteGame = change.GameId }),
    ]);

    /// <summary>The server has it, so it left the queue. Only known while the app runs.</summary>
    public bool HasArrived(Guid id) => Read(() => _arrived.Contains(id));

    public string CopyPath(PendingSave save) => Path.Combine(_copies, save.Copy);

    /// <summary>Adds a session or changes its time.</summary>
    public void Record(Guid key, Guid game, DateTimeOffset startedAt, int minutes, bool isOpen) => Change(() =>
    {
        if (_refused.Contains(key))
        {
            return;
        }

        var index = _sessions.FindIndex(session => session.Key == key);
        if (index < 0)
        {
            _sessions.Add(new PendingSession(key, game, startedAt, minutes, -1, isOpen) { Correction = KnownCorrection?.Invoke() });
        }
        else
        {
            _sessions[index] = _sessions[index] with { Minutes = minutes, IsOpen = isOpen };
            if (IsDone(_sessions[index]))
            {
                _sessions.RemoveAt(index);
            }
        }

        Report(key, game, report => report with { Minutes = minutes });
    });

    public IReadOnlyList<PendingMatch> Matches => Read(() => _matches.ToArray());

    /// <summary>Adds a match, once. One that was left gives its place to what came after it.</summary>
    public void QueueMatch(Guid game, MatchResult result) => Change(() =>
    {
        var at = _matches.FindIndex(match => match.Result.Key == result.Key);
        if (at < 0)
        {
            _matches.Add(new PendingMatch(game, result));
        }
        else if (_matches[at].Result.Left && (!result.Left || result.EndedAt > _matches[at].Result.EndedAt))
        {
            _matches[at] = _matches[at] with { Result = result };
        }
    });

    /// <summary>The server has the match. A newer one with the same key, put here in the meantime, stays.</summary>
    public void AcceptMatch(PendingMatch sent, IReadOnlyList<UnlockedAchievement> unlocked) => Change(() =>
    {
        var key = sent.Result.Key;
        if (_matches.All(match => match.Result.Key != key))
        {
            return;
        }

        if (unlocked.Count > 0)
        {
            Report(key, sent.Game, report => report with { Unlocked = [.. report.Unlocked, .. unlocked] });
        }

        if (_matches.RemoveAll(match => match.Result.Key == key && match.Result.EndedAt == sent.Result.EndedAt
            && match.Result.Left == sent.Result.Left) > 0)
        {
            _arrived.Add(key);
        }
    });

    public void DropMatch(Guid key) => Change(() => _matches.RemoveAll(match => match.Result.Key == key));

    /// <summary>The server has the time of a session.</summary>
    public void Accept(Guid key, int minutes, IReadOnlyList<UnlockedAchievement> unlocked, int? gameMinutes = null) => Change(() =>
    {
        var index = _sessions.FindIndex(session => session.Key == key);
        if (index < 0)
        {
            return;
        }

        var session = _sessions[index] with { SentMinutes = Math.Max(minutes, _sessions[index].SentMinutes) };
        Report(key, session.Game, report => report with
        {
            Unlocked = [.. report.Unlocked, .. unlocked],
            GameMinutes = gameMinutes ?? report.GameMinutes,
        });
        if (session.SentMinutes >= session.Minutes)
        {
            _arrived.Add(key);
        }

        if (IsDone(session))
        {
            _sessions.RemoveAt(index);
        }
        else
        {
            _sessions[index] = session;
        }
    });

    /// <summary>The server refused the session.</summary>
    public void DropSession(Guid key) => Change(() =>
    {
        _refused.Add(key);
        _sessions.RemoveAll(session => session.Key == key);
        _reports.RemoveAll(report => report.Session == key);
    });

    /// <summary>
    /// Keeps a copy of a save, in place of the one of the game (and of the same world) that was waiting. Nothing is kept
    /// when the content is the last one that the server accepted.
    /// </summary>
    /// <exception cref="IOException">The copy could not be written.</exception>
    public void QueueSave(
        Guid game, string fileName, byte[] content, DateTimeOffset takenAt, Guid? session, string? lastHash, bool isHeld = false,
        DateTimeOffset? modifiedAt = null)
        => QueueSave(game, fileName, WriteCopy(content), takenAt, session, lastHash, isHeld, modifiedAt: modifiedAt);

    /// <summary>
    /// Writes a copy, which can be large, without keeping anyone waiting. It then goes to <see cref="QueueSave(Guid, string,
    /// SaveCopy, DateTimeOffset, Guid?, string?, bool)"/> or to <see cref="Discard"/>.
    /// </summary>
    /// <exception cref="IOException">The copy could not be written.</exception>
    public SaveCopy WriteCopy(byte[] content)
    {
        var copy = new SaveCopy(Guid.NewGuid().ToString("N"), Convert.ToHexStringLower(SHA256.HashData(content)));
        CreateCopies();
        _write(Path.Combine(_copies, copy.Name), content);
        return copy;
    }

    public void QueueSave(
        Guid game, string fileName, SaveCopy copy, DateTimeOffset takenAt, Guid? session, string? lastHash, bool isHeld = false,
        string? world = null, DateTimeOffset? modifiedAt = null)
    {
        lock (_gate)
        {
            var isSent = copy.Hash == lastHash;
            if (!isSent && _saves.Any(save => save.Game == game && save.World == world && save.Hash == copy.Hash
                && save.IsHeld == isHeld))
            {
                Discard(copy);
                return;
            }

            Change(() =>
            {
                Remove(save => save.Game == game && save.World == world);
                if (!isSent)
                {
                    _saves.Add(new PendingSave(Guid.NewGuid(), game, fileName, copy.Name, copy.Hash, takenAt)
                    {
                        Session = session,
                        IsHeld = isHeld,
                        World = world,
                        ModifiedAt = modifiedAt,
                    });
                }
            });
            if (isSent)
            {
                Discard(copy);
            }
        }
    }

    public void Discard(SaveCopy copy) => Delete(Path.Combine(_copies, copy.Name));

    public void MarkTried(Guid id, bool mayHaveArrived) => Change(() =>
        _saves = [.. _saves.Select(save => save.Id == id ? save with { MayHaveArrived = mayHaveArrived } : save)]);

    /// <summary>The server has the save.</summary>
    public void Delivered(Guid id, IReadOnlyList<UnlockedAchievement> unlocked) => Change(() =>
    {
        if (_saves.Find(save => save.Id == id) is not { } sent)
        {
            return;
        }

        var session = sent.Session ?? Guid.NewGuid();
        // Without a session to tell about, it is only worth telling what was won.
        if (_reports.Any(report => report.Session == session) || unlocked.Count > 0)
        {
            Report(session, sent.Game, report => report with { Unlocked = [.. report.Unlocked, .. unlocked] });
        }

        _arrived.Add(id);
        Remove(save => save.Id == id);
    });

    public void DropSave(Guid id) => Change(() => Remove(save => save.Id == id));

    public void DropSaves(Guid game) => Change(() => Remove(save => save.Game == game));

    /// <summary>Takes out a copy that waits with a content that the server already has.</summary>
    public void DropSent(Guid game, string hash) => Change(() => Remove(save => save.Game == game && save.Hash == hash && !save.IsHeld));

    /// <summary>Takes out everything of a game.</summary>
    public void DropGame(Guid game)
    {
        lock (_gate)
        {
            foreach (var session in _sessions.Where(session => session.Game == game))
            {
                _refused.Add(session.Key);
            }

            if (_sessions.All(session => session.Game != game) && _saves.All(save => save.Game != game)
                && _reports.All(report => report.Game != game) && _matches.All(match => match.Game != game))
            {
                return;
            }

            Change(() =>
            {
                _sessions.RemoveAll(session => session.Game == game);
                _reports.RemoveAll(report => report.Game == game);
                _matches.RemoveAll(match => match.Game == game);
                Remove(save => save.Game == game);
            });
        }
    }

    public void AwaitSave(Guid session, Guid game, bool awaits)
    {
        lock (_gate)
        {
            // A session too short to be sent has no report, and needs none.
            if (_reports.Any(report => report.Session == session))
            {
                Change(() => Report(session, game, report => report with { AwaitsSave = awaits }));
            }
        }
    }

    /// <summary>Takes out the reports of the sessions about which nothing else will be known.</summary>
    public IReadOnlyList<SessionReport> TakeReports()
    {
        lock (_gate)
        {
            var done = _reports.Where(report => !report.AwaitsSave
                && _sessions.All(session => session.Key != report.Session)
                && _saves.All(save => save.Session != report.Session)).ToList();
            if (done.Count > 0)
            {
                Change(() => _reports.RemoveAll(done.Contains));
            }

            return done;
        }
    }

    /// <summary>Everything that waits now belongs to the link that ended.</summary>
    public void Hold()
    {
        lock (_gate)
        {
            if (_sessions.Count == 0 && _saves.Count == 0 && _reports.Count == 0 && _matches.Count == 0
                && _changes.Length == 0 && _lost.Length == 0)
            {
                return;
            }

            ChangeWaiting(() =>
            {
                _sessions = [.. _sessions.Select(session => session with { IsOpen = false, IsHeld = true })];
                _sessions.RemoveAll(IsDone);
                _saves = [.. _saves.Select(save => save with { IsHeld = true })];
                _reports = [];
                _matches = [.. _matches.Select(match => match with { IsHeld = true })];
                _changes = [.. _changes.Select(change => change with { IsHeld = true })];
                // Of the account that left.
                _lost = [];
            });
        }
    }

    /// <summary>The person wants what was held in the account of now.</summary>
    public void Release() => ChangeWaiting(() =>
    {
        foreach (var session in _sessions.Where(session => session.IsHeld))
        {
            Report(session.Key, session.Game, report => report with { Minutes = session.Minutes });
        }

        // The server of this link has none of it.
        _sessions = [.. _sessions.Select(session => session.IsHeld ? session with { IsHeld = false, SentMinutes = -1 } : session)];
        _saves = [.. _saves.Select(save => save.IsHeld ? save with { IsHeld = false, MayHaveArrived = false } : save)];
        _matches = [.. _matches.Select(match => match with { IsHeld = false })];
        // What was changed since, in the account of now, is the newer.
        _changes =
        [
            .. _changes.Where(change => !change.IsHeld
                    || !_changes.Any(other => !other.IsHeld && other.GameId == change.GameId && other.Field == change.Field))
                .Select(change => change with { IsHeld = false }),
        ];
    });

    public void DropHeld() => ChangeWaiting(() =>
    {
        _changes = [.. _changes.Where(change => !change.IsHeld)];
        _sessions.RemoveAll(session => session.IsHeld);
        _matches.RemoveAll(match => match.IsHeld);
        Remove(save => save.IsHeld);
    });

    public void Clear() => ChangeWaiting(() =>
    {
        _changes = [];
        _lost = [];
        _sessions = [];
        _reports = [];
        _matches = [];
        Remove(_ => true);
    });

    private static bool IsDone(PendingSession session) => !session.IsOpen && session.SentMinutes >= session.Minutes;

    private T Read<T>(Func<T> read)
    {
        lock (_gate)
        {
            return read();
        }
    }

    // Written at once, and told outside the lock when something of the changes is other.
    private void ChangeWaiting(Action change)
    {
        bool isOther;
        lock (_gate)
        {
            var (changes, lost) = (_changes, _lost);
            change();
            isOther = !changes.SequenceEqual(_changes) || !lost.SequenceEqual(_lost);
            if (!isOther)
            {
                (_changes, _lost) = (changes, lost);
            }

            Change(() => { });
        }

        if (isOther)
        {
            ChangesChanged?.Invoke();
        }
    }

    private void Change(Action change)
    {
        lock (_gate)
        {
            change();
            try
            {
                AtomicFile.Write(_path, JsonSerializer.SerializeToUtf8Bytes(new OutboxFile(
                    Version, _sessions, _saves, _reports, _matches.Count > 0 ? _matches : null,
                    _changes.Length > 0 ? JsonSerializer.SerializeToElement([.. _changes], OutboxJson.Default.ListPendingChange) : null,
                    _lost.Length > 0 ? JsonSerializer.SerializeToElement([.. _lost], OutboxJson.Default.ListLostChange) : null),
                    OutboxJson.Default.OutboxFile));
                _isUnwritten = false;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // It stays in memory and is written with the next change, or at the next look.
                _isUnwritten = true;
                _log.Write("Outbox.Save", exception);
            }
        }
    }

    private void Report(Guid session, Guid game, Func<SessionReport, SessionReport> change)
    {
        var index = _reports.FindIndex(report => report.Session == session);
        if (index < 0)
        {
            _reports.Add(change(new SessionReport(session, game, 0)));
        }
        else
        {
            _reports[index] = change(_reports[index]);
        }
    }

    private void Remove(Func<PendingSave, bool> isRemoved)
    {
        foreach (var save in _saves.Where(isRemoved).ToList())
        {
            _saves.Remove(save);
            Delete(CopyPath(save));
        }
    }

    private void Delete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Deleted when the app starts again.
            _log.Write("Outbox.Delete", exception);
        }
    }

    private void CreateCopies()
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(_copies);
        }
        else
        {
            Directory.CreateDirectory(_copies, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private void Load()
    {
        if (!File.Exists(_path))
        {
            return;
        }

        try
        {
            var saved = JsonSerializer.Deserialize(File.ReadAllBytes(_path), OutboxJson.Default.OutboxFile);
            if (saved is not { Version: Version, Sessions: { } sessions, Saves: { } saves, Reports: { } reports }
                || saved.Matches?.Any(match => match is not { Result.Feats: not null }) == true
                || sessions.Any(session => session is null) || reports.Any(report => report is not { Unlocked: not null })
                // The copy is only a name, so that a file edited by hand cannot make another one be sent or deleted.
                || saves.Any(save => save is not { FileName: not null, Hash: not null, Copy: { Length: > 0 } copy }
                    || Path.GetFileName(copy) != copy))
            {
                throw new JsonException("The queue has missing values.");
            }

            (_sessions, _saves, _reports, _matches) = (sessions, saves, reports, saved.Matches ?? []);
            // One by one, so that a damaged change never takes the sessions and saves with it.
            _changes = [.. Usable(saved.Changes, OutboxJson.Default.PendingChange, change => change.IsUsable())];
            _lost = [.. Usable(saved.Lost, OutboxJson.Default.LostChange, lost => lost.Title is not null)];
        }
        catch (JsonException exception)
        {
            _log.Write("Outbox", exception);
            File.Move(_path, _path + ".bad", overwrite: true);
        }
    }

    private IEnumerable<T> Usable<T>(JsonElement? list, JsonTypeInfo<T> type, Func<T, bool> isUsable)
        where T : class
    {
        if (list is not { ValueKind: JsonValueKind.Array } found)
        {
            yield break;
        }

        foreach (var element in found.EnumerateArray())
        {
            T? item = null;
            try
            {
                item = element.Deserialize(type);
            }
            catch (JsonException exception)
            {
                _log.Write("Outbox", exception);
            }

            if (item is not null && isUsable(item))
            {
                yield return item;
            }
        }
    }

    private void DeleteOrphans()
    {
        if (!Directory.Exists(_copies))
        {
            return;
        }

        var kept = _saves.Select(save => save.Copy).ToHashSet();
        foreach (var file in Directory.GetFiles(_copies).Where(file => !kept.Contains(Path.GetFileName(file))))
        {
            Delete(file);
        }
    }

    internal sealed record OutboxFile(int Version, List<PendingSession>? Sessions, List<PendingSave>? Saves, List<SessionReport>? Reports, List<PendingMatch>? Matches = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? Changes = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JsonElement? Lost = null);

    private sealed class Turn(SemaphoreSlim turn) : IDisposable
    {
        public void Dispose() => turn.Release();
    }
}
