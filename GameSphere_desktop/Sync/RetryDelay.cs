namespace GameSphere_desktop.Sync;

/// <summary>How long to wait before trying again by itself: from 1 to 15 minutes, twice as long each time.</summary>
public sealed class RetryDelay
{
    private static readonly TimeSpan Shortest = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan Longest = TimeSpan.FromMinutes(15);
    private TimeSpan _next = Shortest;

    public TimeSpan Next()
    {
        var delay = _next;
        _next = delay * 2 < Longest ? delay * 2 : Longest;
        return delay;
    }

    public void Reset() => _next = Shortest;
}
