namespace GameSphere_desktop.Sync;

/// <summary>
/// One run of a work at a time: who asks during it waits for the same one. <see cref="Again"/> makes it run once more, for
/// when what it reads changed. Only for one thread, that of the window.
/// </summary>
internal sealed class SingleFlight(Action ended)
{
    private Run? _run;

    public bool IsRunning => _run is not null;

    public Task RunAsync(Func<Task> work)
    {
        if (_run is { } running)
        {
            return running.Done.Task;
        }

        var run = _run = new Run();
        _ = LoopAsync(run, work);
        return run.Done.Task;
    }

    public void Again()
    {
        if (_run is { } running)
        {
            running.IsStale = true;
        }
    }

    /// <summary>The next one does not wait for the one of now, which is of no use any more.</summary>
    public void Drop() => _run = null;

    private async Task LoopAsync(Run run, Func<Task> work)
    {
        Exception? failure = null;
        try
        {
            do
            {
                run.IsStale = false;
                await work();
            }
            while (run.IsStale && _run == run);
        }
        catch (Exception exception)
        {
            failure = exception;
        }

        if (_run == run)
        {
            _run = null;
        }

        ended();
        if (failure is null)
        {
            run.Done.SetResult();
        }
        else
        {
            run.Done.SetException(failure);
        }
    }

    private sealed class Run
    {
        public TaskCompletionSource Done { get; } = new();

        public bool IsStale { get; set; }
    }
}
