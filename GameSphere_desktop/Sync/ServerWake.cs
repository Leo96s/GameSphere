using System.Net;

namespace GameSphere_desktop.Sync;

/// <summary>
/// Whether the server is waking up, one state for the whole app. While it is, only this asks, with the warm-up request,
/// and what waits goes when it answers.
/// </summary>
/// <param name="address">Where the site is now.</param>
/// <param name="handlers">Makes the connection of one warm-up.</param>
/// <param name="hasNetwork">Whether this PC is on any network.</param>
public sealed class ServerWake(
    Func<ServerAddress> address, Func<ServerAddress, HttpMessageHandler> handlers, Func<bool> hasNetwork, TimeProvider clock,
    IErrorLog log) : IDisposable
{
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(30);
    // A sleeping host can hold the request instead of refusing it.
    private static readonly TimeSpan SlowAnswer = TimeSpan.FromSeconds(3);
    // Longer than the longest pace of any part, so that what keeps failing stays known.
    private static readonly TimeSpan Remembered = TimeSpan.FromMinutes(20);
    // Since the waking began. The last one ends it.
    private static readonly TimeSpan[] Tries =
        [.. new[] { 5, 10, 20, 30, 60, 90, 120 }.Select(seconds => TimeSpan.FromSeconds(seconds))];
    private static readonly TimeSpan Burst = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan BetweenReturns = TimeSpan.FromMinutes(1);
    private readonly Lock _gate = new();
    // The requests that found no server, and whether the server has answered since without them getting through.
    private readonly Dictionary<string, (long At, bool WasTried)> _failed = [];
    private ITimer? _next;
    private ITimer? _returning;
    private ITimer? _slow;
    private long? _since;
    private long? _lastReturn;
    // After the two minutes, until something answers: the failures that follow are plain offline.
    private bool _gaveUp;
    private bool _wasDown;
    // What waits is told of the next answer also when no waking is in progress.
    private bool _isOwed;
    // Of the address: what was asked of the one before says nothing.
    private int _generation;
    private bool _isAsking;
    private bool _isDisposed;

    public bool IsWaking
    {
        get
        {
            lock (_gate)
            {
                return _since is not null;
            }
        }
    }

    /// <summary><see cref="IsWaking"/> changed. From any thread.</summary>
    public event Action? Changed;

    /// <summary>
    /// The waking ended: true when the server answered. Also true, once, when it answers after the app gave up or the network
    /// comes back. From any thread.
    /// </summary>
    public event Action<bool>? Settled;

    /// <summary>A request found no server: a time out, no connection, or a 502, 503 or 504 of what is in front of it.</summary>
    /// <param name="request">Which one. One that fails again after the server answered does not begin another waking.</param>
    public void Failed(string? request = null)
    {
        var isOnline = IsReachable();
        lock (_gate)
        {
            if (_isDisposed)
            {
                return;
            }

            if (!isOnline)
            {
                _wasDown = true;
                return;
            }

            if (request is not null)
            {
                var isKnown = _failed.TryGetValue(request, out var known) && known.WasTried
                    && clock.GetElapsedTime(known.At) < Remembered;
                _failed[request] = (clock.GetTimestamp(), isKnown);
                if (isKnown)
                {
                    return;
                }
            }

            if (_gaveUp || _since is not null)
            {
                return;
            }

            _since = clock.GetTimestamp();
            Schedule();
        }

        Changed?.Invoke();
    }

    /// <summary>The server answered something, whatever it was.</summary>
    /// <param name="request">Which one, when it was not the warm-up.</param>
    public void Answered(string? request = null)
    {
        bool isBack;
        lock (_gate)
        {
            if (request is not null)
            {
                _failed.Remove(request);
            }

            _gaveUp = false;
            isBack = _since is null && _isOwed && !_wasDown;
            if (isBack)
            {
                _isOwed = false;
                MarkTried();
            }
        }

        if (isBack)
        {
            Settled?.Invoke(true);
        }
        else
        {
            End(answered: true);
        }
    }

    /// <summary>The address changed: nothing of the one before counts.</summary>
    public void Reset()
    {
        lock (_gate)
        {
            _generation++;
            _next?.Dispose();
            _slow?.Dispose();
            _failed.Clear();
            (_since, _next, _slow, _gaveUp, _isOwed, _isAsking) = (null, null, null, false, false, false);
        }

        Changed?.Invoke();
    }

    /// <summary>Asks the server to wake, without the key. Nothing when one is already on the way.</summary>
    public async Task WarmUpAsync()
    {
        var isOnline = IsReachable();
        int generation;
        lock (_gate)
        {
            // Also when asked without a network, so that its return asks again.
            _wasDown |= !isOnline;
            if (_isAsking || _isDisposed)
            {
                return;
            }

            _isAsking = true;
            generation = _generation;
            if (_since is null)
            {
                _slow = clock.CreateTimer(_ => Failed(), null, SlowAnswer, Timeout.InfiniteTimeSpan);
            }
        }

        bool answered;
        try
        {
            var site = address();
            using var client = new HttpClient(handlers(site), disposeHandler: true) { Timeout = Timeout.InfiniteTimeSpan };
            using var limit = new CancellationTokenSource(TimeLimit, clock);
            using var response = await client.GetAsync(
                new Uri(site.Uri, "/api/warm-up"), HttpCompletionOption.ResponseHeadersRead, limit.Token);
            // An older server answers 404, which also says that it is up.
            answered = response.StatusCode
                is not (HttpStatusCode.BadGateway or HttpStatusCode.ServiceUnavailable or HttpStatusCode.GatewayTimeout);
        }
        // A server that cannot be reached is expected, and says nothing.
        catch (Exception exception) when (exception is HttpRequestException or IOException or OperationCanceledException)
        {
            answered = false;
        }
        catch (Exception exception)
        {
            log.Write("ServerWake", exception);
            answered = false;
        }

        lock (_gate)
        {
            if (generation != _generation)
            {
                return;
            }

            _isAsking = false;
            _slow?.Dispose();
            _slow = null;
        }

        if (answered)
        {
            Answered();
        }
        else if (!IsReachable())
        {
            lock (_gate)
            {
                _wasDown = true;
            }

            End(answered: false);
        }
        else if (!IsWaking)
        {
            Failed();
        }
        else
        {
            bool isOver;
            lock (_gate)
            {
                isOver = _since is not null && !Schedule();
                _gaveUp |= isOver;
                _isOwed |= isOver;
            }

            if (isOver)
            {
                End(answered: false);
            }
        }
    }

    /// <summary>The system says that the network changed.</summary>
    public void NetworkChanged()
    {
        var isOnline = IsReachable();
        lock (_gate)
        {
            if (_isDisposed)
            {
                return;
            }

            if (!isOnline)
            {
                _wasDown = true;
                _returning?.Dispose();
                _returning = null;
            }
            else if (_wasDown)
            {
                // The changes come in bursts: this waits for them to stop.
                Return(Burst);
            }
        }

        if (!isOnline)
        {
            End(answered: false);
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _isDisposed = true;
            _next?.Dispose();
            _slow?.Dispose();
            _returning?.Dispose();
        }
    }

    // Inside the lock.
    private void MarkTried()
    {
        foreach (var (request, known) in _failed)
        {
            _failed[request] = (known.At, true);
        }
    }

    // The site in this PC needs no network.
    private bool IsReachable() => address().Uri.IsLoopback || hasNetwork();

    private void Return(TimeSpan after)
    {
        _returning?.Dispose();
        _returning = clock.CreateTimer(_ => OnReturn(), null, after, Timeout.InfiniteTimeSpan);
    }

    private void OnReturn()
    {
        lock (_gate)
        {
            if (_isDisposed || !_wasDown)
            {
                return;
            }

            if (_lastReturn is { } last && BetweenReturns - clock.GetElapsedTime(last) is var wait && wait > TimeSpan.Zero)
            {
                Return(wait);
                return;
            }

            (_wasDown, _gaveUp, _isOwed, _lastReturn) = (false, false, true, clock.GetTimestamp());
        }

        _ = WarmUpAsync();
    }

    /// <returns>False when the two minutes are over. Inside the lock.</returns>
    private bool Schedule()
    {
        var elapsed = clock.GetElapsedTime(_since!.Value);
        _next?.Dispose();
        _next = null;
        foreach (var at in Tries)
        {
            if (at > elapsed)
            {
                _next = clock.CreateTimer(_ => _ = WarmUpAsync(), null, at - elapsed, Timeout.InfiniteTimeSpan);
                return true;
            }
        }

        return false;
    }

    private void End(bool answered)
    {
        lock (_gate)
        {
            if (_since is null)
            {
                return;
            }

            _next?.Dispose();
            (_since, _next) = (null, null);
            if (answered)
            {
                _isOwed = false;
                MarkTried();
            }
        }

        Changed?.Invoke();
        Settled?.Invoke(answered);
    }
}
