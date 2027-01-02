using GameSphere_desktop.Sync;

namespace GameSphere_desktop.ViewModels;

/// <summary>
/// The one place that knows what is being done, so that the app is never closed in the middle of it. Everything asked of
/// the site is counted by itself, whoever asks; what also works on this PC says when it starts and ends. Can be used from
/// any thread.
/// </summary>
public sealed class WorkInProgress
{
    private int _exchanging;
    private int _inWindow;

    /// <summary>Something is going to or coming from the site or a store.</summary>
    public bool IsExchanging => Volatile.Read(ref _exchanging) > 0;

    /// <summary>Something that the person started in the window: a box, a choice of a file, a file being written.</summary>
    public bool IsInWindow => Volatile.Read(ref _inWindow) > 0;

    /// <summary>Until the returned value is disposed.</summary>
    public IDisposable Exchange()
    {
        Interlocked.Increment(ref _exchanging);
        return new End(() => Interlocked.Decrement(ref _exchanging));
    }

    /// <summary>Until the returned value is disposed.</summary>
    public IDisposable InWindow()
    {
        Interlocked.Increment(ref _inWindow);
        return new End(() => Interlocked.Decrement(ref _inWindow));
    }

    /// <summary>The same server, with each of its calls counted, also those of its parts.</summary>
    public IServerLink Watch(IServerLink server) => new CountedServerLink(server, Exchange);

    /// <summary>The same desktop, with each choice of a file or folder counted while it is open.</summary>
    public IDesktop Watch(IDesktop desktop) => new CountedDesktop(desktop, InWindow);

    private sealed class End(Action end) : IDisposable
    {
        private Action? _end = end;

        public void Dispose() => Interlocked.Exchange(ref _end, null)?.Invoke();
    }
}
