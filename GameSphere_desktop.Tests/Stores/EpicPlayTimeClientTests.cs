using System.Net;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Stores;

/// <summary>A fake Epic: the real one is never contacted.</summary>
public sealed class EpicPlayTimeClientTests
{
    private readonly ManualClock _clock = new() { SkipsWaits = false };

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static HeroicLogin Login => new(FakeHeroic.Account, FakeHeroic.Token);

    [Fact]
    public async Task Asks_only_the_fixed_address_with_the_session_and_gives_whole_minutes()
    {
        var epic = new FakeHandler(_ => FakeHandler.Json(
            """[{"accountId":"x","artifactId":"Sugar","totalTime":3659},{"artifactId":"Short","totalTime":59}]"""));

        var minutes = await Read(epic);

        Assert.Equal(new Dictionary<string, int> { ["Sugar"] = 60, ["Short"] = 0 }, minutes);
        var sent = Assert.Single(epic.Requests);
        Assert.Equal(HttpMethod.Get, sent.Method);
        Assert.Equal(
            $"https://library-service.live.use1a.on.epicgames.com/library/api/public/playtime/account/{FakeHeroic.Account}/all",
            sent.Uri.ToString());
        Assert.Equal($"bearer {FakeHeroic.Token}", sent.Authorization);
    }

    [Theory]
    [InlineData(401, true)]
    [InlineData(403, true)]
    [InlineData(302, false)]
    [InlineData(404, false)]
    [InlineData(429, false)]
    public async Task A_refusal_is_not_asked_again(int status, bool isExpired)
    {
        var epic = new FakeHandler(_ => FakeHandler.Error(status));

        var failure = await Assert.ThrowsAsync<EpicException>(() => Read(epic));

        Assert.Equal(isExpired, failure.IsExpired);
        Assert.Single(epic.Requests);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_failure_of_the_network_or_of_epic_is_asked_again_once(bool isNetwork)
    {
        var epic = new FakeHandler(_ => isNetwork ? throw new HttpRequestException("No connection.") : FakeHandler.Error(503));

        var failure = await Assert.ThrowsAsync<EpicException>(() => Read(epic));

        Assert.False(failure.IsExpired);
        Assert.Equal(2, epic.Requests.Count);
        Assert.DoesNotContain(FakeHeroic.Token, failure.ToString());
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("<html>")]
    [InlineData("[null]")]
    [InlineData("""[{"artifactId":"a","totalTime":60},{"artifactId":"b"}]""")]
    [InlineData("""[{"artifactId":"a","totalTime":-1}]""")]
    [InlineData("""[{"artifactId":"a","totalTime":1e30}]""")]
    [InlineData("""[{"artifactId":"a","totalTime":360000060}]""")]
    [InlineData("""[{"artifactId":"a","totalTime":"60"}]""")]
    [InlineData("""[{"artifactId":"","totalTime":60}]""")]
    [InlineData("""[{"artifactId":7,"totalTime":60}]""")]
    public async Task One_thing_wrong_spoils_the_whole_answer(string answer) =>
        Assert.False((await Assert.ThrowsAsync<EpicException>(() => Read(new FakeHandler(_ => FakeHandler.Json(answer))))).IsExpired);

    [Fact]
    public async Task More_than_10000_games_or_2_mb_is_not_read()
    {
        var many = "[" + string.Join(',', Enumerable.Range(0, 10_001).Select(i => $$"""{"artifactId":"{{i}}","totalTime":60}""")) + "]";
        await Assert.ThrowsAsync<EpicException>(() => Read(new FakeHandler(_ => FakeHandler.Json(many))));

        var large = "[" + new string(' ', 2 * 1024 * 1024) + "]";
        await Assert.ThrowsAsync<EpicException>(() => Read(new FakeHandler(_ => FakeHandler.Json(large))));
    }

    [Fact]
    public async Task Waits_at_most_15_seconds()
    {
        var epic = new FakeHandler(async request =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, request.Token);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var reading = Read(epic);
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            while (epic.Requests.Count < attempt)
            {
                await Task.Yield();
            }

            _clock.Advance(TimeSpan.FromSeconds(15));
        }

        await Assert.ThrowsAsync<EpicException>(() => reading);
    }

    private Task<IReadOnlyDictionary<string, int>> Read(HttpMessageHandler epic) =>
        new EpicPlayTimeClient(epic, _clock).ReadAsync(Login, Token);
}
