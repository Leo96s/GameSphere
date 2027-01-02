using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests;

/// <summary>The cleaning after use runs once, when asked, and never by itself again.</summary>
public sealed class MemoryTidyTests
{
    private readonly ManualClock _clock = new() { SkipsWaits = false };

    [Fact]
    public void It_cleans_once_after_the_wait()
    {
        var cleaned = 0;
        using var tidy = new MemoryTidy(_clock, () => cleaned++);

        tidy.Ask(TimeSpan.FromSeconds(15));
        _clock.Advance(TimeSpan.FromSeconds(14));
        Assert.Equal(0, cleaned);
        _clock.Advance(TimeSpan.FromSeconds(1));
        _clock.Advance(TimeSpan.FromHours(8));

        Assert.Equal(1, cleaned);
    }

    [Fact]
    public void A_new_ask_takes_the_place_of_the_one_that_waits()
    {
        var cleaned = 0;
        using var tidy = new MemoryTidy(_clock, () => cleaned++);

        tidy.Ask(TimeSpan.FromSeconds(15));
        tidy.Ask(TimeSpan.FromSeconds(5));
        _clock.Advance(TimeSpan.FromMinutes(1));

        Assert.Equal(1, cleaned);
    }

    [Fact]
    public void Not_after_it_is_cancelled()
    {
        var cleaned = 0;
        using var tidy = new MemoryTidy(_clock, () => cleaned++);

        tidy.Ask(TimeSpan.FromSeconds(5));
        tidy.Cancel();
        _clock.Advance(TimeSpan.FromHours(1));

        Assert.Equal(0, cleaned);
    }

    [Fact]
    public void The_real_cleaning_runs_on_this_system() => MemoryTidy.Clean();
}
