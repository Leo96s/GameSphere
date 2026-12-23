using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

public sealed class RetryDelayTests
{
    [Fact]
    public void Waits_grow_from_1_to_15_minutes_and_start_again()
    {
        var delay = new RetryDelay();

        var waits = Enumerable.Range(0, 8).Select(_ => delay.Next().TotalMinutes).ToList();

        Assert.Equal(1, waits[0]);
        Assert.Equal(waits.Order(), waits);
        Assert.True(waits[1] > waits[0]);
        Assert.Equal([15.0, 15.0], waits[^2..]);
        delay.Reset();
        Assert.Equal(1, delay.Next().TotalMinutes);
    }
}
