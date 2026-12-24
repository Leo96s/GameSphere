using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Tracking;

public sealed class GameWatcherTests
{
    private static readonly Guid Game = Guid.NewGuid();
    private readonly ManualClock _clock = new() { SkipsWaits = false };
    private readonly GameWatcher _watcher;

    public GameWatcherTests() => _watcher = new GameWatcher(_clock);

    private WatchResult After(int seconds, params Guid[] seen)
    {
        _clock.Advance(TimeSpan.FromSeconds(seconds));
        return _watcher.Look(seen.ToHashSet());
    }

    private void Play(int seconds)
    {
        for (var i = 0; i < seconds; i += 5)
        {
            After(5, Game);
        }
    }

    [Fact]
    public void A_game_starts_when_seen_and_ends_after_15_seconds_without_it()
    {
        var start = _clock.GetUtcNow();
        var opened = Assert.Single(After(0, Game).Opened);
        Play(125);

        Assert.Empty(After(5).Closed);
        Assert.Empty(After(5).Closed);
        var closed = Assert.Single(After(5).Closed);

        Assert.Equal((opened.Key, start, 2), (closed.Key, closed.StartedAt, closed.Minutes));
        Assert.Equal(TimeSpan.FromSeconds(125), closed.Played);
    }

    [Fact]
    public void A_short_gap_is_the_same_session()
    {
        var key = After(0, Game).Opened[0].Key;
        After(5);

        var again = After(5, Game);

        Assert.Empty(again.Opened);
        Assert.Equal((key, TimeSpan.FromSeconds(10)), (again.Open[0].Key, again.Open[0].Played));
    }

    [Fact]
    public void The_time_the_pc_was_asleep_does_not_count()
    {
        After(0, Game);
        Play(60);

        var awake = After(3600, Game);
        var later = After(5, Game);

        Assert.Equal(TimeSpan.FromSeconds(60), awake.Open[0].Played);
        Assert.Equal(TimeSpan.FromSeconds(65), later.Open[0].Played);
    }

    [Fact]
    public void Closing_everything_ends_the_sessions_and_the_next_look_starts_new_ones()
    {
        var key = After(0, Game).Opened[0].Key;
        Play(60);

        var closed = Assert.Single(_watcher.CloseAll());
        var next = Assert.Single(After(5, Game).Opened);

        Assert.Equal((key, 1), (closed.Key, closed.Minutes));
        Assert.NotEqual(key, next.Key);
    }
}
