namespace GameSphere_desktop.Tracking;

/// <summary>A time in which a game was open.</summary>
/// <param name="Game">The <see cref="Sync.LocalGame.Id"/>.</param>
/// <param name="Key">What tells the server that two reports are of the same session.</param>
public sealed record WatchedSession(Guid Game, Guid Key, DateTimeOffset StartedAt, TimeSpan Played)
{
    public int Minutes => (int)Played.TotalMinutes;
}

/// <param name="Open">All that are open, with the ones just opened.</param>
public sealed record WatchResult(
    IReadOnlyList<WatchedSession> Opened, IReadOnlyList<WatchedSession> Open, IReadOnlyList<WatchedSession> Closed);

/// <summary>Counts the time of the games that are seen open. Not safe to use from two threads at once.</summary>
public sealed class GameWatcher(TimeProvider clock)
{
    private static readonly TimeSpan GoneAfter = TimeSpan.FromSeconds(15);
    // Longer between two looks and the PC was asleep.
    private static readonly TimeSpan LongestGap = TimeSpan.FromSeconds(30);
    private readonly Dictionary<Guid, (WatchedSession Session, long SeenAt)> _open = [];

    /// <param name="seen">The games open now.</param>
    public WatchResult Look(IReadOnlySet<Guid> seen)
    {
        var now = clock.GetTimestamp();
        var opened = new List<WatchedSession>();
        var closed = new List<WatchedSession>();
        foreach (var (game, (session, seenAt)) in _open.ToList())
        {
            var gap = clock.GetElapsedTime(seenAt, now);
            if (seen.Contains(game))
            {
                _open[game] = (gap > LongestGap ? session : session with { Played = session.Played + gap }, now);
            }
            else if (gap >= GoneAfter)
            {
                _open.Remove(game);
                closed.Add(session);
            }
        }

        foreach (var game in seen.Where(game => !_open.ContainsKey(game)))
        {
            var session = new WatchedSession(game, Guid.NewGuid(), clock.GetUtcNow(), TimeSpan.Zero);
            _open[game] = (session, now);
            opened.Add(session);
        }

        return new WatchResult(opened, [.. _open.Values.Select(open => open.Session)], closed);
    }

    /// <summary>Forgets an open game, without saying that it closed.</summary>
    public void Drop(Guid game) => _open.Remove(game);

    public IReadOnlyList<WatchedSession> CloseAll()
    {
        WatchedSession[] closed = [.. _open.Values.Select(open => open.Session)];
        _open.Clear();
        return closed;
    }
}
