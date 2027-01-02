using System.IO.Pipes;
using System.Runtime.Versioning;

namespace GameSphere_desktop;

/// <summary>
/// Keeps one app open for each person and data folder. Another one only asks the first to show its window: the channel
/// belongs to the person, understands a single word and answers it with one byte.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private const PipeOptions OnlyThisPerson = PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous;
    // The end of the line says that the word is complete, because the sender stays connected for the answer.
    private static readonly byte[] Show = "show\n"u8.ToArray();
    private static readonly byte[] Shown = [1];
    private static readonly TimeSpan BetweenTries = TimeSpan.FromMilliseconds(20);
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(5);
    private readonly CancellationTokenSource _closing = new();
    private readonly string _name;
    // At most one of the two: what is held while the app is open.
    private readonly Mutex? _mutex;
    private readonly FileStream? _lock;

    // EWOULDBLOCK of Linux, which is what .NET gives for a lock that another holds.
    private const int AlreadyHeld = 11;

    private SingleInstance(string name) => _name = name;

    private SingleInstance(string name, Mutex mutex) => (_name, _mutex) = (name, mutex);

    private SingleInstance(string name, FileStream held) => (_name, _lock) = (name, held);

    /// <summary>Null when the app is already open. Has to be disposed in the same thread.</summary>
    public static SingleInstance? TryTake(string name)
    {
        if (!OperatingSystem.IsWindows())
        {
            return TryLock(name);
        }

        // The person may have more than one session.
        var mutex = new Mutex(false, name, new NamedWaitHandleOptions { CurrentUserOnly = true, CurrentSessionOnly = false });
        try
        {
            if (mutex.WaitOne(TimeSpan.Zero))
            {
                return new SingleInstance(name, mutex);
            }
        }
        catch (AbandonedMutexException)
        {
            // The last one crashed, and now it belongs to this one.
            return new SingleInstance(name, mutex);
        }

        mutex.Dispose();
        return null;
    }

    /// <summary>Asks the app that is open to show its window. True only when it answered.</summary>
    public static bool AskToShow(string name)
    {
        using var limit = new CancellationTokenSource(AnswerLimit);
        try
        {
            // Outside the caller's context, which is blocked until the end.
            Task.Run(() => AskUntilAnsweredAsync(name, limit.Token)).GetAwaiter().GetResult();
            return true;
        }
        catch (Exception exception) when (exception is OperationCanceledException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"GameSphere is open but did not answer: {exception.GetType().Name}");
            return false;
        }
    }

    public async void Listen(Action show, IErrorLog log)
    {
        while (!_closing.IsCancellationRequested)
        {
            try
            {
                await WaitForOneAsync(show);
            }
            catch (OperationCanceledException) when (_closing.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or OperationCanceledException)
            {
                log.Write("SingleInstance", exception);
                // So that a lasting failure does not keep the processor busy.
                await Task.Delay(AnswerLimit);
            }
        }
    }

    public void Dispose()
    {
        _closing.Cancel();
        _mutex?.ReleaseMutex();
        _mutex?.Dispose();
        _lock?.Dispose();
    }

    // Compiled to native code, each process on Linux has named mutexes of its own. A locked file is held by the system, and
    // let go when the process ends in any way.
    [UnsupportedOSPlatform("windows")]
    private static SingleInstance? TryLock(string name)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
        };
        // One for each person, whatever the session. Without it, as outside a desktop, the folder of the person.
        var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        var own = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        foreach (var folder in new[] { Directory.Exists(runtime) ? runtime : null, own })
        {
            if (string.IsNullOrEmpty(folder))
            {
                continue;
            }

            try
            {
                Directory.CreateDirectory(folder);
                return new SingleInstance(name, new FileStream(Path.Combine(folder, name + ".lock"), options));
            }
            catch (IOException exception) when (exception.HResult == AlreadyHeld)
            {
                return null;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Console.Error.WriteLine($"GameSphere cannot lock in one folder: {exception.GetType().Name}");
            }
        }

        // Better two apps than none.
        return new SingleInstance(name);
    }

    private static async Task AskUntilAnsweredAsync(string name, CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                await using var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, OnlyThisPerson);
                await pipe.ConnectAsync(cancellationToken);
                await pipe.WriteAsync(Show, cancellationToken);
                if (await pipe.ReadAsync(new byte[Shown.Length], cancellationToken) > 0)
                {
                    return;
                }
            }
            catch (IOException)
            {
                // The channel closes after each request, and may have closed on this one: it is tried again below.
            }

            await Task.Delay(BetweenTries, cancellationToken);
        }
    }

    private async Task WaitForOneAsync(Action show)
    {
        await using var pipe = new NamedPipeServerStream(_name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, OnlyThisPerson);
        await pipe.WaitForConnectionAsync(_closing.Token);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        limit.CancelAfter(AnswerLimit);
        var word = new byte[Show.Length];
        var read = await pipe.ReadAtLeastAsync(word, word.Length, throwOnEndOfStream: false, limit.Token);
        if (!word.AsSpan(0, read).SequenceEqual(Show))
        {
            return;
        }

        show();
        try
        {
            await pipe.WriteAsync(Shown, limit.Token);
        }
        catch (IOException)
        {
            // The one that asked is gone, and the window is already shown.
        }
    }
}
