using System.Net.Http;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Contract B, from the plan: when the warm-up is asked, and what counts as waking.</summary>
public sealed class WakingStateIndependentTests : IDisposable
{
    private readonly ManualClock _clock = new() { SkipsWaits = false };
    private readonly List<(string Host, TaskCompletionSource<HttpResponseMessage> Answer)> _asked = [];
    private readonly ServerWake _wake;
    private ServerAddress _address = At("https://one.example.org");
    private bool _isOnline = true;

    public WakingStateIndependentTests() => _wake = new ServerWake(
        () => _address,
        _ => new FakeHandler(request =>
        {
            var answer = new TaskCompletionSource<HttpResponseMessage>();
            request.Token.Register(() => answer.TrySetCanceled());
            _asked.Add((request.Uri.Host, answer));
            return answer.Task;
        }),
        () => _isOnline, _clock, new MemoryLog());

    public void Dispose() => _wake.Dispose();

    private static ServerAddress At(string text)
    {
        Assert.True(ServerAddress.TryParse(text, out var address));
        return address;
    }

    // The answers come in other threads.
    private async Task PassAsync(int seconds)
    {
        for (var second = 0; second < seconds; second++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }
    }

    private async Task AnswerAsync(int index, int status)
    {
        _asked[index].Answer.SetResult(FakeHandler.Error(status));
        await Task.Delay(30, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_start_with_no_network_asks_when_the_network_arrives()
    {
        _isOnline = false;
        var first = _wake.WarmUpAsync();
        _asked[0].Answer.SetException(new HttpRequestException("No network."));
        await first;

        // The system tells only that it is there now.
        _isOnline = true;
        _wake.NetworkChanged();
        await PassAsync(10);

        Assert.Equal(2, _asked.Count);
    }

    [Fact]
    public async Task A_server_that_never_answers_is_asked_by_one_probe_at_a_time_and_given_up_after_two_minutes()
    {
        _wake.Failed();
        var most = 0;
        var at = new List<int>();
        for (var second = 1; second <= 300; second++)
        {
            var before = _asked.Count;
            await PassAsync(1);
            if (_asked.Count > before)
            {
                at.Add(second);
            }

            most = Math.Max(most, _asked.Count(found => !found.Answer.Task.IsCompleted));
        }

        Assert.Equal(1, most);
        Assert.Equal(5, at[0]);
        Assert.True(at[^1] <= 120, string.Join(',', at));
        Assert.False(_wake.IsWaking);
    }

    [Fact]
    public async Task While_the_warm_up_of_the_start_is_on_the_way_no_second_one_goes()
    {
        var start = _wake.WarmUpAsync();
        _ = _wake.WarmUpAsync();
        _wake.Failed();
        await PassAsync(7);

        Assert.Single(_asked);
        await AnswerAsync(0, 204);
        await start;
        Assert.False(_wake.IsWaking);
    }

    [Fact]
    public async Task A_probe_of_the_old_address_that_fails_after_the_change_does_not_wake_the_new_one()
    {
        var old = _wake.WarmUpAsync();
        _address = At("https://two.example.org");
        _wake.Reset();

        await AnswerAsync(0, 503);
        await old;

        Assert.False(_wake.IsWaking);
    }

    [Fact]
    public async Task A_change_of_address_while_waking_ends_it()
    {
        _wake.Failed();
        _address = At("https://two.example.org");
        _wake.Reset();
        await PassAsync(200);

        Assert.False(_wake.IsWaking);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task Losing_the_network_while_waking_ends_it_and_nothing_more_is_asked()
    {
        var settled = new List<bool>();
        _wake.Settled += settled.Add;
        _wake.Failed();
        _isOnline = false;
        _wake.NetworkChanged();
        await PassAsync(200);

        Assert.False(_wake.IsWaking);
        Assert.Empty(_asked);
        Assert.Equal([false], settled);
    }

    [Fact]
    public async Task Closed_during_a_probe_nothing_more_is_asked()
    {
        _wake.Failed();
        await PassAsync(5);
        _wake.Dispose();
        await AnswerAsync(0, 503);
        await PassAsync(200);

        Assert.Single(_asked);
    }

    [Theory]
    [InlineData(500, null, 1)]
    [InlineData(401, null, 1)]
    [InlineData(404, "game_not_found", 1)]
    [InlineData(404, "device_not_found", 1)]
    [InlineData(429, null, 4)]
    [InlineData(503, "steam_unavailable", 4)]
    public async Task An_answer_of_the_server_is_no_waking_and_is_repeated_as_before(int status, string? code, int requests)
    {
        var handler = new FakeHandler(_ => FakeHandler.Error(status, code));
        var api = new GameSphereApi(handler, _address, () => "gsd_a", new ManualClock(), _wake);

        await Assert.ThrowsAsync<ApiException>(
            () => api.ReportSessionAsync(1, Guid.NewGuid(), _clock.GetUtcNow(), 5, TestContext.Current.CancellationToken));

        Assert.False(_wake.IsWaking);
        Assert.Equal(requests, handler.Requests.Count);
    }

    [Fact]
    public async Task What_the_app_cancels_is_no_waking()
    {
        using var stop = new CancellationTokenSource();
        var handler = new FakeHandler(HttpResponseMessage (request) =>
        {
            stop.Cancel();
            throw new OperationCanceledException(request.Token);
        });
        var api = new GameSphereApi(handler, _address, () => "gsd_a", _clock, _wake);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => api.CheckAsync(stop.Token));

        Assert.False(_wake.IsWaking);
    }
}
