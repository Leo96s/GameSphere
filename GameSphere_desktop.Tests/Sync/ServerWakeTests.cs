using System.Net.Http;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>The one state of a server that is waking up.</summary>
public sealed class ServerWakeTests : IDisposable
{
    private readonly ManualClock _clock = new() { SkipsWaits = false };
    private readonly FakeHandler _probes;
    private readonly ServerWake _wake;
    private readonly List<bool> _settled = [];
    private readonly ServerAddress _address;
    private int _answer = 503;
    private bool _isOnline = true;

    public ServerWakeTests()
    {
        Assert.True(ServerAddress.TryParse("https://example.org", out var address));
        _address = address;
        _probes = new FakeHandler(_ => _answer == 0 ? throw new HttpRequestException("No route.") : FakeHandler.Error(_answer));
        _wake = new ServerWake(() => _address, _ => _probes, () => _isOnline, _clock, new MemoryLog());
        _wake.Settled += _settled.Add;
    }

    public void Dispose() => _wake.Dispose();

    private void Pass(int seconds)
    {
        for (var second = 0; second < seconds; second++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
        }
    }

    [Fact]
    public void It_asks_at_the_exact_times_and_gives_up_after_two_minutes()
    {
        var asked = new List<int>();
        _wake.Failed();
        for (var second = 1; second <= 600; second++)
        {
            var before = _probes.Requests.Count;
            Pass(1);
            if (_probes.Requests.Count > before)
            {
                asked.Add(second);
            }

            Assert.Equal(second < 120, _wake.IsWaking);
        }

        Assert.Equal([5, 10, 20, 30, 60, 90, 120], asked);
        Assert.Equal([false], _settled);
        // The failures of the normal pace do not begin it again.
        _wake.Failed();
        Assert.False(_wake.IsWaking);
        _wake.Answered();
        _wake.Failed();
        Assert.True(_wake.IsWaking);
    }

    [Theory]
    [InlineData(204)]
    [InlineData(404)]
    [InlineData(500)]
    [InlineData(429)]
    public void An_answer_in_the_middle_ends_it(int status)
    {
        _wake.Failed();
        Pass(10);
        _answer = status;
        Pass(10);

        Assert.False(_wake.IsWaking);
        Assert.Equal([true], _settled);
        Pass(300);
        Assert.Equal(3, _probes.Requests.Count);
    }

    [Fact]
    public async Task The_warm_up_has_no_key_and_begins_it_when_nothing_answers()
    {
        _answer = 0;
        await _wake.WarmUpAsync();

        var request = Assert.Single(_probes.Requests);
        Assert.Equal("/api/warm-up", request.Uri.AbsolutePath);
        Assert.Null(request.Authorization);
        Assert.True(_wake.IsWaking);
    }

    [Fact]
    public void Without_a_network_there_is_no_waking()
    {
        _isOnline = false;
        _wake.Failed();

        Assert.False(_wake.IsWaking);
    }

    [Fact]
    public void A_network_that_returns_asks_once_for_a_burst_and_once_a_minute()
    {
        _answer = 204;
        void Flap()
        {
            _isOnline = false;
            _wake.NetworkChanged();
            _isOnline = true;
            _wake.NetworkChanged();
            _wake.NetworkChanged();
        }

        _wake.NetworkChanged();
        Pass(10);
        Assert.Empty(_probes.Requests);
        Flap();
        Pass(10);
        Assert.Single(_probes.Requests);
        Flap();
        Pass(40);
        Assert.Single(_probes.Requests);
        Pass(20);
        Assert.Equal(2, _probes.Requests.Count);
    }

    [Theory]
    [InlineData(502)]
    [InlineData(503)]
    [InlineData(504)]
    [InlineData(0)]
    public async Task A_request_that_finds_no_server_is_not_repeated_by_itself(int status)
    {
        var handler = new FakeHandler(_ => status == 0 ? throw new HttpRequestException("No route.") : FakeHandler.Error(status));
        var api = new GameSphereApi(handler, _address, () => "gsd_a", _clock, _wake);
        var token = TestContext.Current.CancellationToken;

        await Assert.ThrowsAsync<ApiException>(() => api.ReportSessionAsync(1, Guid.NewGuid(), _clock.GetUtcNow(), 5, token));
        await Assert.ThrowsAsync<ApiException>(() => api.UploadSaveAsync(1, "a.sav", [1], token));

        Assert.Equal(2, handler.Requests.Count);
        Assert.True(_wake.IsWaking);
    }

    [Theory]
    [InlineData(500, null)]
    [InlineData(401, null)]
    [InlineData(400, null)]
    [InlineData(503, "unavailable")]
    public async Task An_answer_of_the_server_is_not_waking(int status, string? code)
    {
        var handler = new FakeHandler(_ => FakeHandler.Error(status, code));
        var api = new GameSphereApi(handler, _address, () => "gsd_a", _clock, _wake);
        _wake.Failed();

        await Assert.ThrowsAsync<ApiException>(() => api.UploadSaveAsync(1, "a.sav", [1], TestContext.Current.CancellationToken));

        Assert.False(_wake.IsWaking);
    }
}
