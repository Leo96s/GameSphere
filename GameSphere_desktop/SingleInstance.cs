using System.IO.Pipes;

namespace GameSphere_desktop;

/// <summary>
/// Keeps one app open for each person and data folder. Another one only asks the first to show its window: the channel
/// belongs to the person and understands a single word.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private const PipeOptions OnlyThisPerson = PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous;
    private static readonly byte[] Show = "show"u8.ToArray();
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(5);
    private readonly CancellationTokenSource _closing = new();
    private readonly string _name;
    private readonly Mutex _mutex;

    private SingleInstance(string name, Mutex mutex) => (_name, _mutex) = (name, mutex);

    /// <summary>Null when the app is already open. Has to be disposed in the same thread.</summary>
    public static SingleInstance? TryTake(string name)
    {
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

    /// <summary>Asks the app that is open to show its window.</summary>
    public static bool AskToShow(string name)
    {
        try
        {
            using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out, OnlyThisPerson);
            pipe.Connect(AnswerLimit);
            pipe.Write(Show);
            return true;
        }
        catch (Exception exception) when (exception is IOException or TimeoutException or UnauthorizedAccessException)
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
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }

    private async Task WaitForOneAsync(Action show)
    {
        await using var pipe = new NamedPipeServerStream(_name, PipeDirection.In, 1, PipeTransmissionMode.Byte, OnlyThisPerson);
        await pipe.WaitForConnectionAsync(_closing.Token);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        limit.CancelAfter(AnswerLimit);
        // One more, to know that the word ends there.
        var word = new byte[Show.Length + 1];
        var read = await pipe.ReadAtLeastAsync(word, word.Length, throwOnEndOfStream: false, limit.Token);
        if (word.AsSpan(0, read).SequenceEqual(Show))
        {
            show();
        }
    }
}
