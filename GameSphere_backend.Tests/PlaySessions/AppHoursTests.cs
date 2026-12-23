#nullable enable

using System;
using System.Linq;
using GameSphere_backend.Features.PlaySessions;
using Xunit;

namespace GameSphere_backend.Tests.PlaySessions;

public sealed class AppHoursTests
{
    private static readonly DateTime Anchor = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static PlaySession Session(double startedMinutesFromAnchor, int minutes) =>
        new() { Key = Guid.NewGuid(), StartedAt = Anchor.AddMinutes(startedMinutesFromAnchor), Minutes = minutes };

    [Theory]
    [InlineData(0, 40, 140)]
    [InlineData(5, 40, 140)]
    [InlineData(-30, 40, 110)]
    // Rounded up: in case of doubt less is counted.
    [InlineData(-30.1, 40, 109)]
    [InlineData(-90, 40, 100)]
    public void Only_the_time_after_the_start_counts(double started, int minutes, int expected) =>
        Assert.Equal(expected, AppHours.Total(100, Anchor, [Session(started, minutes)]));

    [Fact]
    public void A_start_without_a_date_counts_every_session_whole() =>
        Assert.Equal(70, AppHours.Total(0, null, [Session(-500, 30), Session(500, 40)]));

    [Fact]
    public void The_order_changes_nothing_and_there_is_a_largest_number()
    {
        PlaySession[] sessions = [Session(-10, 25), Session(1, 5), Session(-100, 3)];

        Assert.Equal(AppHours.Total(7, Anchor, sessions), AppHours.Total(7, Anchor, sessions.Reverse()));
        Assert.Equal(100_000 * 60, AppHours.Total(100_000 * 60, null, sessions));
    }
}
