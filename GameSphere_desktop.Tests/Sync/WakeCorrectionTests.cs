using System.Net.Http;
using System.Net.NetworkInformation;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>When waking begins, what is noted, and what is told to what waits.</summary>
public sealed class WakeCorrectionTests : IDisposable
{
    private readonly ManualClock _clock = new() { SkipsWaits = false };
    private readonly MemoryLog _log = new();
    private readonly List<bool> _settled = [];
    private readonly List<TaskCompletionSource<HttpResponseMessage>> _asked = [];
    private readonly ServerWake _wake;
    private Func<HttpResponseMessage>? _answer;
    private bool _isOnline = true;

    public WakeCorrectionTests()
    {
        Assert.True(ServerAddress.TryParse("https://example.org", out var address));
        _wake = new ServerWake(
            () => address,
            _ => new FakeHandler(request =>
            {
                var held = new TaskCompletionSource<HttpResponseMessage>();
                request.Token.Register(() => held.TrySetCanceled(request.Token));
                _asked.Add(held);
                if (_answer is { } answer)
                {
                    held.SetResult(answer());
                }

                return held.Task;
            }),
            () => _isOnline, _clock, _log);
        _wake.Settled += _settled.Add;
    }

    public void Dispose() => _wake.Dispose();

    private async Task PassAsync(int seconds)
    {
        for (var second = 0; second < seconds; second++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(1, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_server_that_cannot_be_reached_is_not_noted()
    {
        _answer = () => throw new HttpRequestException("Refused.");
        await _wake.WarmUpAsync();
        _wake.Reset();
        _answer = null;
        var held = _wake.WarmUpAsync();
        await PassAsync(40);
        await held;

        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task What_was_not_expected_of_the_warm_up_is_noted()
    {
        _answer = () => throw new InvalidOperationException("Broken.");
        await _wake.WarmUpAsync();

        Assert.Single(_log.Entries);
    }

    [Fact]
    public async Task A_slow_warm_up_begins_the_waking_after_three_seconds_and_a_late_answer_is_used()
    {
        var start = _wake.WarmUpAsync();
        await PassAsync(2);
        Assert.False(_wake.IsWaking);
        await PassAsync(1);
        Assert.True(_wake.IsWaking);
        await PassAsync(17);
        Assert.Single(_asked);

        _asked[0].TrySetResult(FakeHandler.Error(204));
        await start;

        Assert.False(_wake.IsWaking);
        Assert.Equal([true], _settled);
    }

    [Fact]
    public async Task A_slow_warm_up_with_no_network_is_no_waking()
    {
        _isOnline = false;
        _ = _wake.WarmUpAsync();
        await PassAsync(10);

        Assert.False(_wake.IsWaking);
    }

    [Fact]
    public void An_answer_after_giving_up_is_told_once()
    {
        _answer = () => FakeHandler.Error(503);
        _wake.Failed();
        for (var second = 0; second < 200; second++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            SpinWait.SpinUntil(() => _asked.All(held => held.Task.IsCompleted), 100);
            Thread.Sleep(1);
        }

        Assert.Equal([false], _settled);
        _wake.Answered();
        _wake.Answered();

        Assert.Equal([false, true], _settled);
    }

    [Fact]
    public async Task A_network_that_returns_is_told_once_without_a_waking_before()
    {
        _answer = () => FakeHandler.Error(204);
        _isOnline = false;
        _wake.NetworkChanged();
        _isOnline = true;
        _wake.NetworkChanged();
        _wake.NetworkChanged();
        await PassAsync(10);
        _wake.Answered();

        Assert.Equal([true], _settled);
    }

    [Theory]
    // Containers and virtual machines: up, with no way out.
    [InlineData(OperationalStatus.Up, NetworkInterfaceType.Ethernet, false, false)]
    [InlineData(OperationalStatus.Up, NetworkInterfaceType.Tunnel, true, false)]
    [InlineData(OperationalStatus.Up, NetworkInterfaceType.Loopback, true, false)]
    [InlineData(OperationalStatus.Down, NetworkInterfaceType.Ethernet, true, false)]
    [InlineData(OperationalStatus.Up, NetworkInterfaceType.Wireless80211, true, true)]
    public void A_network_is_an_adapter_that_is_up_and_has_a_gateway(
        OperationalStatus status, NetworkInterfaceType type, bool hasGateway, bool expected) =>
        Assert.Equal(expected, SystemNetwork.IsConnected(() => [(status, type, hasGateway)]));

    [Fact]
    public void When_the_system_cannot_tell_it_counts_as_connected()
    {
        Assert.True(SystemNetwork.IsConnected(() => throw new NetworkInformationException()));
        Assert.True(SystemNetwork.IsConnected(() => []));
        // The real one only has to answer.
        SystemNetwork.IsConnected();
    }
}
