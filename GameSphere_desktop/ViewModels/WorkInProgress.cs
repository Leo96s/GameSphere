using System.Reflection;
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

    /// <summary>The same server, with each of its calls counted, also those of operations still to be written.</summary>
    public IServerLink Watch(IServerLink server) => (IServerLink)Counting.Of(typeof(IServerLink), server, Exchange);

    /// <summary>The same desktop, with each choice of a file or folder counted while it is open.</summary>
    public IDesktop Watch(IDesktop desktop) => (IDesktop)Counting.Of(typeof(IDesktop), desktop, InWindow);

    private sealed class End(Action end) : IDisposable
    {
        private Action? _end = end;

        public void Dispose() => Interlocked.Exchange(ref _end, null)?.Invoke();
    }
}

/// <summary>Counts each call of an interface that returns a task, until the task ends.</summary>
public class Counting : DispatchProxy
{
    private object _target = null!;
    private Func<IDisposable> _start = null!;

    internal static object Of(Type contract, object target, Func<IDisposable> start)
    {
        var proxy = (Counting)Create(contract, typeof(Counting));
        (proxy._target, proxy._start) = (target, start);
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var method = targetMethod!;
        if (!typeof(Task).IsAssignableFrom(method.ReturnType))
        {
            var value = method.Invoke(_target, BindingFlags.DoNotWrapExceptions, null, args, null);
            // The parts of the server are watched as well.
            return value is not null && method.ReturnType.IsInterface && method.ReturnType.Namespace == typeof(ILibrarySite).Namespace
                ? Of(method.ReturnType, value, _start)
                : value;
        }

        var work = _start();
        try
        {
            var task = (Task)method.Invoke(_target, BindingFlags.DoNotWrapExceptions, null, args, null)!;
            // Registered first, so it has ended when who asked goes on.
            _ = task.ContinueWith(
                _ => work.Dispose(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            return task;
        }
        catch
        {
            work.Dispose();
            throw;
        }
    }
}
