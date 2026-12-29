using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Copies;

/// <summary>
/// The full copies kept in this PC: makes them one at a time, keeps them within the limits and lets the person manage
/// them. Can be used from any thread; <see cref="Changed"/> runs in the thread of the window. Nothing of this leaves the PC.
/// </summary>
public sealed class CopyService : IDisposable
{
    private const string Temporary = ".gscopy.tmp";
    private const long Gigabyte = 1024L * 1024 * 1024;
    private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan LongestClose = TimeSpan.FromSeconds(3);

    private readonly LocalState _state;
    private readonly IMinecraftFolders _minecraft;
    private readonly TimeProvider _clock;
    private readonly IErrorLog _log;
    private readonly Action<Action> _onUi;
    private readonly Func<string, long> _freeSpace;
    private readonly string _temporaryFolder;
    private readonly long _bytesPerGb;
    private readonly string _defaultFolder;
    private readonly CopyIndex _index;
    private readonly Lock _gate = new();
    private readonly Queue<string> _todo = new();
    private readonly CancellationTokenSource _closing = new();
    private Task _worker = Task.CompletedTask;
    private bool _isWorking;
    private (WaitingCopy Job, CancellationTokenSource Stop)? _current;
    // The copy being made was stopped because its game was opened.
    private bool _isForGame;
    private readonly List<Task> _saves = [];
    // What the disk said of each file, so that it is not asked again at each percent of a copy.
    private readonly Dictionary<string, bool> _seen = new(RealPath.Comparer);
    private int _percent;

    /// <param name="freeSpace">What is free in the disk of a folder, when it is not asked to the system.</param>
    /// <param name="temporaryFolder">Where no copies can be kept, when it is not that of the system.</param>
    /// <param name="bytesPerGb">For tests of the limit of space.</param>
    public CopyService(
        DataFolder folder, LocalState state, IMinecraftFolders minecraft, TimeProvider clock, IErrorLog log, Action<Action> onUi,
        Func<string, long>? freeSpace = null, string? temporaryFolder = null, long bytesPerGb = Gigabyte)
    {
        (_state, _minecraft, _clock, _log, _onUi) = (state, minecraft, clock, log, onUi);
        _freeSpace = freeSpace ?? FreeSpace;
        _temporaryFolder = temporaryFolder ?? Path.GetTempPath();
        _bytesPerGb = bytesPerGb;
        _defaultFolder = folder.FilePath("copies");
        _index = new CopyIndex(folder, log);
    }

    /// <summary>A copy, what waits or the progress changed.</summary>
    public event Action? Changed;

    /// <summary>The game is open or its files are still being written, so it is not copied now.</summary>
    public Func<Guid, bool> InUse { get; set; } = _ => false;

    /// <summary>Where new copies go.</summary>
    public string Folder => _state.Settings.CopiesFolder ?? _defaultFolder;

    /// <summary>The chosen folder is not there, such as a disk that was unplugged.</summary>
    public bool IsFolderMissing => _state.Settings.CopiesFolder is { } chosen && !Directory.Exists(chosen);

    public int PerItem => Math.Max(1, _state.Settings.CopiesPerItem);

    public int MaxGb => Math.Max(1, _state.Settings.CopiesMaxGb);

    /// <summary>The space of the copies that are there.</summary>
    public long UsedBytes
    {
        get
        {
            CopyEntry[] copies;
            lock (_gate)
            {
                copies = [.. _index.Copies];
            }

            return copies.Where(copy => IsThere(copy.FilePath)).Sum(copy => copy.Bytes);
        }
    }

    public CopyProgress? Progress
    {
        get
        {
            lock (_gate)
            {
                return _current is { Job.Request: var request } ? new CopyProgress(request.Subject, request.Game, _percent) : null;
            }
        }
    }

    /// <summary>Every world and save that has copies or waits for one.</summary>
    public IReadOnlyList<CopySubject> Subjects
    {
        get
        {
            CopyEntry[] all;
            WaitingCopy[] waits;
            (string Subject, int Percent)? now;
            lock (_gate)
            {
                (all, waits) = ([.. _index.Copies], [.. _index.Waiting]);
                now = _current is { Job.Request.Subject: var subject } ? (subject, _percent) : null;
            }

            // The disk is looked at outside the lock, because a slow one would stop everything else.
            return
            [
                .. all.Select(copy => copy.Subject).Concat(waits.Select(waiting => waiting.Request.Subject)).Distinct().Select(key =>
                {
                    var copies = all.Where(copy => copy.Subject == key).OrderByDescending(copy => copy.TakenAt).ToList();
                    var waiting = Array.Find(waits, found => found.Request.Subject == key);
                    var (kind, game, name, from) = waiting is { Request: var wanted }
                        ? (wanted.Kind, wanted.Game, wanted.Name, wanted.From)
                        : (copies[0].Kind, copies[0].Game, copies[0].Name, copies[0].From);
                    return new CopySubject(
                        key, kind, game, name, from, [.. copies.Select(copy => new CopyRow(copy, !IsThere(copy.FilePath)))],
                        waiting?.Reason, now?.Subject == key ? now?.Percent : null);
                }),
            ];
        }
    }

    /// <summary>The work of now, which ends when nothing else can be copied.</summary>
    public Task Idle
    {
        get
        {
            lock (_gate)
            {
                return _worker;
            }
        }
    }

    /// <summary>
    /// Once, when the app opens: deletes what was left half written, lists the copies of the folders that the index does
    /// not know and tries again what waits.
    /// </summary>
    public Task StartAsync() => Task.Run(() =>
    {
        string[] folders;
        CopyEntry[] known;
        lock (_gate)
        {
            known = [.. _index.Copies];
            folders =
            [
                .. new[] { _defaultFolder, Folder }.Concat(_state.Settings.UsedCopyFolders ?? [])
                    .Concat(known.Select(copy => copy.Folder)).Distinct(RealPath.Comparer),
            ];
        }

        // Read outside the lock, because a disk can be slow and the screens ask meanwhile.
        var found = new List<CopyEntry>();
        foreach (var folder in folders)
        {
            Attempt("Copies.Start", () => Clean(folder, known, found));
        }

        lock (_gate)
        {
            var isChanged = false;
            foreach (var entry in found.Where(entry => _index.Copies.All(
                copy => copy.Id != entry.Id && !RealPath.Comparer.Equals(copy.FilePath, entry.FilePath))))
            {
                _index.Copies.Add(entry);
                isChanged = true;
            }

            if (isChanged)
            {
                _index.Save();
            }
        }

        Notify();
        return Retry();
    });

    /// <summary>
    /// Marks something to be copied. <see cref="Retry"/> starts the work. A copy of another file of the same subject that is
    /// being made stops, and this one is made after it.
    /// </summary>
    public void Request(CopyRequest request)
    {
        lock (_gate)
        {
            _index.Waiting.RemoveAll(waiting => waiting.Request.Subject == request.Subject);
            _index.Waiting.Add(new WaitingCopy(request, CopyWait.Waiting));
            _index.Save();
            if (_current is { } current && current.Job.Request.Subject == request.Subject
                && !RealPath.Comparer.Equals(current.Job.Request.Source, request.Source))
            {
                if (!_todo.Contains(request.Subject))
                {
                    _todo.Enqueue(request.Subject);
                }

                current.Stop.Cancel();
            }
        }

        Notify();
    }

    /// <summary>Tries again everything that waits, one at a time, outside the thread of who asks.</summary>
    public Task Retry()
    {
        lock (_gate)
        {
            foreach (var waiting in _index.Waiting)
            {
                if (!_todo.Contains(waiting.Request.Subject) && !ReferenceEquals(_current?.Job, waiting))
                {
                    _todo.Enqueue(waiting.Request.Subject);
                }
            }

            if (!_isWorking && _todo.Count > 0 && !_closing.IsCancellationRequested)
            {
                _isWorking = true;
                _worker = Task.Run(Work);
            }

            return _worker;
        }
    }

    /// <summary>The game was opened: its copy stops and waits.</summary>
    public void Cancel(Guid game)
    {
        lock (_gate)
        {
            if (_current is { } current && current.Job.Request.Game == game && !current.Stop.IsCancellationRequested)
            {
                _isForGame = true;
                current.Stop.Cancel();
            }
        }
    }

    /// <summary>Stops the copy being made and the ones after it. They stay waiting.</summary>
    public void CancelAll()
    {
        lock (_gate)
        {
            _todo.Clear();
            _current?.Stop.Cancel();
        }
    }

    /// <summary>The game left the library: nothing of it waits, and the copies made stay.</summary>
    public void Forget(Guid game) => Drop(request => request.Game == game);

    /// <summary>Its save is no longer that file: what waits or is being copied of it is dropped. The copies made stay.</summary>
    public void DropSaves(Guid game) => Drop(request => request.Game == game && request.Kind == CopyKind.Save);

    private void Drop(Func<CopyRequest, bool> isDropped)
    {
        lock (_gate)
        {
            if (_current is { } current && isDropped(current.Job.Request))
            {
                current.Stop.Cancel();
            }

            if (_index.Waiting.RemoveAll(waiting => isDropped(waiting.Request)) > 0)
            {
                _index.Save();
            }
        }

        Notify();
    }

    public CopyFolderAnswer CheckFolder(string path)
    {
        if (!Directory.Exists(path))
        {
            return CopyFolderAnswer.Missing;
        }

        try
        {
            var real = RealPath.Of(path);
            return IsInGame(Path.Combine(real, "copy")) || RealPath.IsInside(real, RealPath.Of(_temporaryFolder))
                ? CopyFolderAnswer.Refused
                : CopyFolderAnswer.Kept;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _log.Write("Copies.Folder", exception);
            return CopyFolderAnswer.Refused;
        }
    }

    /// <summary>It is the only copy of its world or save that is there.</summary>
    public bool IsOnly(Guid id)
    {
        CopyEntry[] copies;
        lock (_gate)
        {
            copies = [.. _index.Copies];
        }

        return Array.Find(copies, copy => copy.Id == id) is { } found
            && !copies.Any(copy => copy.Subject == found.Subject && copy.Id != id && File.Exists(copy.FilePath));
    }

    /// <returns>False when the file could not be deleted, and the copy stays.</returns>
    public Task<bool> DeleteAsync(Guid id) => Task.Run(() =>
    {
        lock (_gate)
        {
            if (_index.Copies.Find(copy => copy.Id == id) is not { } found)
            {
                return true;
            }

            // In a folder that is not there, the file may still exist.
            if (!Directory.Exists(found.Folder) || !Attempt("Copies.Delete", () => File.Delete(found.FilePath)))
            {
                return false;
            }

            _index.Copies.Remove(found);
            _index.Save();
        }

        Notify();
        return true;
    });

    /// <summary>Takes off the list a copy whose file is not there.</summary>
    public void RemoveMissing(Guid id)
    {
        lock (_gate)
        {
            // In a folder that is not there, the file may still exist.
            if (_index.Copies.RemoveAll(copy => copy.Id == id && Directory.Exists(copy.Folder) && !File.Exists(copy.FilePath)) > 0)
            {
                _index.Save();
            }
        }

        Notify();
    }

    /// <summary>
    /// Writes a copy elsewhere, first under a temporary name. An existing file is only replaced because the system already
    /// asked the person, when the destination was chosen.
    /// </summary>
    /// <param name="progress">From 0 to 100.</param>
    /// <exception cref="OperationCanceledException">It was cancelled, and nothing was left.</exception>
    public Task<CopySaveAnswer> SaveElsewhereAsync(
        Guid id, string destination, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        var save = SaveUntilClosedAsync(id, destination, progress, cancellationToken);
        lock (_gate)
        {
            _saves.RemoveAll(done => done.IsCompleted);
            _saves.Add(save);
        }

        return save;
    }

    // Closing the app stops it too.
    private async Task<CopySaveAnswer> SaveUntilClosedAsync(
        Guid id, string destination, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closing.Token);
        // Not back to the thread of who asked, which can be the one that waits for this while the app closes.
        return await Task.Run(() => SaveElsewhere(id, destination, progress, stop.Token), stop.Token).ConfigureAwait(false);
    }

    private CopySaveAnswer SaveElsewhere(Guid id, string destination, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        CopyEntry? found;
        lock (_gate)
        {
            found = _index.Copies.Find(copy => copy.Id == id);
        }

        if (found is null || !File.Exists(found.FilePath))
        {
            return CopySaveAnswer.Missing;
        }

        string? temporary = null;
        try
        {
            var full = Path.GetFullPath(destination);
            var real = Path.Combine(RealPath.Of(Path.GetDirectoryName(full)!), Path.GetFileName(full));
            lock (_gate)
            {
                if (IsInGame(real) || IsInGame(RealPath.Of(full))
                    || _index.Copies.Any(copy => RealPath.Comparer.Equals(RealPath.Of(copy.FilePath), real)))
                {
                    return CopySaveAnswer.Refused;
                }
            }

            if (_freeSpace(Path.GetDirectoryName(real)!) < found.Bytes)
            {
                return CopySaveAnswer.NoSpace;
            }

            temporary = $"{real}.{Guid.NewGuid():N}{Temporary}";
            using (var from = File.OpenRead(found.FilePath))
            using (var into = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                var buffer = new byte[128 * 1024];
                var done = 0L;
                for (var read = from.Read(buffer); read > 0; read = from.Read(buffer))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    into.Write(buffer, 0, read);
                    done += read;
                    progress?.Report((int)(done * 100 / Math.Max(1, from.Length)));
                }

                into.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, real, overwrite: true);
            return CopySaveAnswer.Saved;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _log.Write("Copies.SaveElsewhere", exception);
            return CopySaveAnswer.Failed;
        }
        finally
        {
            if (temporary is not null)
            {
                Attempt("Copies.SaveElsewhere", () => File.Delete(temporary));
            }
        }
    }

    public void Dispose()
    {
        _closing.Cancel();
        CancelAll();
        Task[] saves;
        lock (_gate)
        {
            saves = [.. _saves];
        }

        try
        {
            // Briefly, until the temporary files are deleted.
            Task.WaitAll(saves, LongestClose);
        }
        catch (AggregateException)
        {
            // Cancelled, and who asked for each one is told.
        }
    }

    private async Task Work()
    {
        while (true)
        {
            WaitingCopy job;
            CancellationTokenSource stop;
            lock (_gate)
            {
                WaitingCopy? next = null;
                while (next is null && _todo.TryDequeue(out var subject))
                {
                    next = _index.Waiting.Find(waiting => waiting.Request.Subject == subject);
                }

                if (next is null || _closing.IsCancellationRequested)
                {
                    _isWorking = false;
                    return;
                }

                job = next;
                stop = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
                (_current, _percent, _isForGame) = ((job, stop), 0, false);
                lock (_seen)
                {
                    _seen.Clear();
                }
            }

            using var watch = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            var watching = WatchAsync(job.Request.Game, stop, watch.Token);
            try
            {
                Run(job, stop.Token);
            }
            catch (Exception exception)
            {
                // One bad copy must not end all the others.
                _log.Write("Copies.Work", exception);
                Mark(job, CopyWait.Failed);
            }
            finally
            {
                lock (_gate)
                {
                    _current = null;
                }

                await watch.CancelAsync();
                await watching;
                stop.Dispose();
                Notify();
            }

            await Task.Yield();
        }
    }

    // Asked here too, because nobody looks at the programs while following is paused or the PC is not linked.
    private async Task WatchAsync(Guid game, CancellationTokenSource copy, CancellationToken cancellationToken)
    {
        try
        {
            while (true)
            {
                await Task.Delay(AskAgain, _clock, cancellationToken).ConfigureAwait(false);
                if (!InUse(game))
                {
                    continue;
                }

                lock (_gate)
                {
                    if (_current?.Stop == copy)
                    {
                        Cancel(game);
                    }
                }

                Notify();
                return;
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The copy ended.
        }
        catch (Exception exception)
        {
            _log.Write("Copies.InUse", exception);
        }
    }

    private void Run(WaitingCopy job, CancellationToken cancellationToken)
    {
        var request = job.Request;
        var game = _state.Games.FirstOrDefault(found => found.Id == request.Game);
        if (game is null or { Status: LocalGameStatus.Skipped })
        {
            Drop(job);
            return;
        }

        // Asked outside the lock, because it looks at the programs.
        if (InUse(request.Game))
        {
            return;
        }

        if (!Directory.Exists(request.Source) && !File.Exists(request.Source))
        {
            // Deleted by the person, unless what holds it is gone too, as when a disk is unplugged.
            if (Directory.Exists(Path.GetDirectoryName(request.Source)))
            {
                Drop(job);
            }
            else
            {
                Mark(job, CopyWait.Failed);
            }

            return;
        }

        // Without a seed, only the path tells a world, and that was looked at above.
        if (request is { Kind: CopyKind.World, HasSeed: true })
        {
            var (key, hasSeed) = new MinecraftWorlds(_minecraft, _log).Identify(request.Source);
            if (!hasSeed)
            {
                Mark(job, CopyWait.Failed);
                return;
            }

            // Another world in the same folder, which has its own request.
            if (key != request.Subject)
            {
                Drop(job);
                return;
            }
        }

        var folder = Folder;
        if (IsFolderMissing)
        {
            Mark(job, CopyWait.FolderMissing);
            return;
        }

        Notify();
        var id = Guid.NewGuid();
        var takenAt = _clock.GetUtcNow();
        var temporary = Path.Combine(folder, $"{id:N}{Temporary}");
        try
        {
            if (folder == _defaultFolder)
            {
                Create(folder);
            }

            var manifest = new CopyManifest(1, id, request.Subject, request.Kind, request.Game, request.Name, request.From, takenAt);
            CopyArchive.Write(request.Source, temporary, manifest, _freeSpace(folder), Report, cancellationToken);
            var added = new CopyEntry(
                id, request.Subject, request.Kind, request.Game, request.Name, request.From, folder,
                FileName(request.Name, takenAt, id), new FileInfo(temporary).Length, takenAt);
            Keep(job, added, temporary, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Cancelled is only said of the game being opened.
            Mark(job, _isForGame ? CopyWait.Cancelled : CopyWait.Waiting);
        }
        catch (NoSpaceException exception)
        {
            _log.Write("Copies.Space", exception);
            Mark(job, CopyWait.NoSpace);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            _log.Write("Copies.Copy", exception);
            Mark(job, CopyWait.Failed);
        }
        finally
        {
            Attempt("Copies.Temporary", () => File.Delete(temporary));
        }
    }

    // The new one is already verified, so older ones can give it their place.
    private void Keep(WaitingCopy job, CopyEntry added, string temporary, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var there = _index.Copies.Where(copy => File.Exists(copy.FilePath)).ToList();
            if (CopyPlan.For(there, added, PerItem, MaxGb * _bytesPerGb) is not { } doomed)
            {
                Mark(job, CopyWait.NoSpace);
                return;
            }

            File.Move(temporary, added.FilePath);
            foreach (var old in doomed.Where(old => Attempt("Copies.Delete", () => File.Delete(old.FilePath))))
            {
                _index.Copies.Remove(old);
            }

            _index.Copies.Add(added);
            // Asked for again in the meantime, it still waits.
            _index.Waiting.RemoveAll(waiting => ReferenceEquals(waiting, job));
            _index.Save();
        }
    }

    private void Report(int percent)
    {
        lock (_gate)
        {
            if (percent == _percent)
            {
                return;
            }

            _percent = percent;
        }

        Notify();
    }

    private void Mark(WaitingCopy job, CopyWait reason)
    {
        lock (_gate)
        {
            var index = _index.Waiting.FindIndex(waiting => ReferenceEquals(waiting, job));
            if (index >= 0)
            {
                _index.Waiting[index] = job with { Reason = reason };
                _index.Save();
            }
        }
    }

    private void Drop(WaitingCopy job)
    {
        lock (_gate)
        {
            _index.Waiting.RemoveAll(waiting => ReferenceEquals(waiting, job));
            _index.Save();
        }
    }

    // Deletes what was left half written and adds to the list the copies that the index does not know.
    private void Clean(string folder, IReadOnlyList<CopyEntry> known, List<CopyEntry> found)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var file in Directory.GetFiles(folder, "*" + Temporary))
        {
            Attempt("Copies.Temporary", () => File.Delete(file));
        }

        foreach (var file in Directory.GetFiles(folder, "*.zip"))
        {
            Attempt("Copies.Found", () =>
            {
                if (known.All(copy => !RealPath.Comparer.Equals(copy.FilePath, file))
                    && CopyArchive.ReadManifest(file) is { } manifest)
                {
                    found.Add(new CopyEntry(
                        manifest.Id, manifest.Subject, manifest.Kind, manifest.Game, manifest.Name, manifest.From, folder,
                        Path.GetFileName(file), new FileInfo(file).Length, manifest.TakenAt));
                }
            });
        }
    }

    /// <summary>In a world or in a game folder, where the app never writes.</summary>
    private bool IsInGame(string path)
    {
        if (MinecraftWorlds.IsInsideWorld(path))
        {
            return true;
        }

        var games = _state.Games
            .Where(game => game is { IsProgram: false, Store: not GameStore.Minecraft } && Directory.Exists(game.Path))
            .Select(game => game.Path);
        return _minecraft.Current().Select(folder => folder.Path).Concat(games)
            .Any(folder => RealPath.IsInside(path, RealPath.Of(folder)));
    }

    // Readable, so that the person finds it in the folder.
    private static string FileName(string name, DateTimeOffset takenAt, Guid id)
    {
        var clean = string.Concat(name.Select(letter => char.IsControl(letter) || "/\\:*?\"<>|".Contains(letter) ? '_' : letter))
            .Trim(' ', '.');
        clean = clean.Length == 0 ? "copy" : clean.Length <= 60 ? clean : clean[..60].TrimEnd();
        var date = takenAt.ToLocalTime().ToString("yyyy-MM-dd HH-mm-ss", CultureInfo.InvariantCulture);
        return $"{clean} {date} {id.ToString("N")[..8]}.zip";
    }

    private static void Create(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
        }
        else
        {
            Directory.CreateDirectory(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private bool IsThere(string path)
    {
        lock (_seen)
        {
            if (_current is not null && _seen.TryGetValue(path, out var known))
            {
                return known;
            }
        }

        var isThere = File.Exists(path);
        lock (_seen)
        {
            _seen[path] = isThere;
        }

        return isThere;
    }

    private static long FreeSpace(string folder)
    {
        if (!OperatingSystem.IsWindows())
        {
            return new DriveInfo(folder).AvailableFreeSpace;
        }

        // Also answers for a folder of the network, which DriveInfo does not. Such a path has to end with a separator.
        return GetDiskFreeSpaceEx(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, out var free, 0, 0)
            ? (long)Math.Min(free, long.MaxValue)
            : throw new IOException("The free space could not be asked.");
    }

    [DllImport("kernel32.dll", EntryPoint = "GetDiskFreeSpaceExW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetDiskFreeSpaceEx(string folder, out ulong freeForCaller, nint total, nint totalFree);

    private bool Attempt(string where, Action step)
    {
        try
        {
            step();
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException
            or JsonException or ArgumentException)
        {
            _log.Write(where, exception);
            return false;
        }
    }

    private void Notify() => _onUi(() => Changed?.Invoke());
}
