using System.Net;
using System.Text;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

public sealed class GameSphereApiTests
{
    private const string Key = "gsd_0123456789abcdefghijklmnopqrstuvwxyzABCDEFG";
    private const string Started = """{"deviceCode":"device-code","userCode":"BCDF-GHJK","expiresInSeconds":600,"intervalSeconds":5}""";
    private const string Pc = """{"id":7,"name":"My PC","platform":"linux","createdAt":"2026-12-23T10:00:00Z","lastUsedAt":"2026-12-23T10:00:00Z"}""";
    private const string Imported = """[{"gameId":1,"isNew":true}]""";
    private static readonly GameToImport Celeste = new("Celeste", 5, 504230, 30);
    private readonly ManualClock _clock = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private GameSphereApi Api(HttpMessageHandler handler, string? key = Key, string address = "https://games.example.com")
    {
        Assert.True(ServerAddress.TryParse(address, out var parsed));
        return new GameSphereApi(handler, parsed, () => key, _clock);
    }

    [Fact]
    public async Task The_key_goes_only_where_it_is_needed()
    {
        var handler = new FakeHandler(request => FakeHandler.Json(request.Path switch
        {
            "/api/devices/pairings" => Started,
            "/api/devices/pairings/token" => """{"token":"gsd_other"}""",
            "/api/devices/current" => Pc,
            _ => Imported,
        }));
        var api = Api(handler);

        await api.StartPairingAsync("My PC", "linux", Token);
        await api.TakeTokenAsync("device-code", Token);
        await api.CheckAsync(Token);
        await api.ImportAsync([Celeste], Token);
        await api.UnlinkAsync(Token);

        Assert.Equal([null, null, $"Device {Key}", $"Device {Key}", $"Device {Key}"], handler.Requests.Select(request => request.Authorization));
        Assert.Equal((HttpMethod.Delete, "/api/devices/current"), (handler.Requests[^1].Method, handler.Requests[^1].Path));
        Assert.All(handler.Requests, request =>
        {
            Assert.Equal("https://games.example.com", request.Uri.GetLeftPart(UriPartial.Authority));
            Assert.DoesNotContain(Key, request.Uri.ToString());
            Assert.DoesNotContain(Key, request.Body);
        });
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("gsd_a\r\nX-Other: 1")]
    [InlineData("gsd_a b")]
    public async Task Without_a_usable_key_nothing_is_sent(string? key)
    {
        var handler = new FakeHandler(_ => FakeHandler.Json(Imported));

        var failure = await Assert.ThrowsAsync<ApiException>(() => Api(handler, key).ImportAsync([Celeste], Token));

        Assert.Equal(ApiFailure.Unauthorized, failure.Kind);
        Assert.Empty(handler.Requests);
    }

    [Theory]
    [InlineData(301)]
    [InlineData(302)]
    [InlineData(307)]
    [InlineData(308)]
    public async Task A_redirect_is_a_failure_and_is_not_followed(int status)
    {
        var handler = new FakeHandler(_ =>
        {
            var response = FakeHandler.Error(status);
            response.Headers.Location = new Uri("https://evil.example.com/");
            return response;
        });

        var failure = await Assert.ThrowsAsync<ApiException>(() => Api(handler).CheckAsync(Token));

        Assert.Equal(ApiFailure.Server, failure.Kind);
        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData(401, null, ApiFailure.Unauthorized)]
    [InlineData(400, "session_invalid", ApiFailure.Rejected)]
    [InlineData(403, null, ApiFailure.Rejected)]
    [InlineData(409, "device_limit", ApiFailure.Rejected)]
    [InlineData(500, null, ApiFailure.Server)]
    public async Task Each_refusal_has_its_kind_and_is_not_repeated(int status, string? code, ApiFailure expected)
    {
        var handler = new FakeHandler(_ => FakeHandler.Error(status, code));

        var failure = await Assert.ThrowsAsync<ApiException>(() => Api(handler).ImportAsync([Celeste], Token));

        Assert.Equal((expected, code, status), (failure.Kind, failure.Code, failure.Status));
        Assert.Single(handler.Requests);
        Assert.Empty(_clock.Waits);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("<html>Welcome</html>")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("[null]")]
    [InlineData("""[{"gameId":0,"isNew":true}]""")]
    [InlineData("""[{"gameId":1,"isNew":true},{"gameId":2,"isNew":true}]""")]
    [InlineData("""[{"gameId":"x","isNew":true}]""")]
    public async Task An_import_answer_that_makes_no_sense_is_a_failure(string answer)
    {
        var failure = await Assert.ThrowsAsync<ApiException>(
            () => Api(new FakeHandler(_ => FakeHandler.Json(answer))).ImportAsync([Celeste], Token));

        Assert.Equal(ApiFailure.Server, failure.Kind);
    }

    [Theory]
    [InlineData("[]")]
    [InlineData("""[{"gameId":null,"match":null,"candidates":null}]""")]
    [InlineData("""[{"gameId":null,"match":null,"candidates":[null]}]""")]
    [InlineData("""[{"gameId":null,"match":{"catalogId":0,"title":"A"},"candidates":[]}]""")]
    [InlineData("""[{"gameId":null,"match":{"catalogId":1,"title":null},"candidates":[]}]""")]
    public async Task A_match_answer_that_makes_no_sense_is_a_failure(string answer)
    {
        var failure = await Assert.ThrowsAsync<ApiException>(
            () => Api(new FakeHandler(_ => FakeHandler.Json(answer))).MatchAsync([new GameToMatch("Celeste", null)], Token));

        Assert.Equal(ApiFailure.Server, failure.Kind);
    }

    [Fact]
    public async Task Titles_of_the_catalogue_are_cleaned_and_one_with_nothing_left_is_not_offered()
    {
        const string answer = """
            [{"gameId":null,"match":{"catalogId":1,"title":"\u0001\t"},
              "candidates":[{"catalogId":2,"title":"Odd\tName\u0085"},{"catalogId":3,"title":"\n"}]}]
            """;

        var game = Assert.Single(await Api(new FakeHandler(_ => FakeHandler.Json(answer))).MatchAsync([new GameToMatch("Odd", null)], Token));

        Assert.Null(game.Match);
        Assert.Equal(new CatalogMatch(2, "OddName", null, null), Assert.Single(game.Candidates));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_answer_over_2_mb_is_a_failure(bool saysItsSize)
    {
        var body = Encoding.UTF8.GetBytes(Imported + new string(' ', 2 * 1024 * 1024));
        var handler = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = saysItsSize ? new ByteArrayContent(body) : new StreamContent(new OneWayStream(body)),
        });

        var failure = await Assert.ThrowsAsync<ApiException>(() => Api(handler).ImportAsync([Celeste], Token));

        Assert.Equal(ApiFailure.Server, failure.Kind);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task An_answer_of_2_mb_is_read()
    {
        var body = Encoding.UTF8.GetBytes(Imported.PadRight(2 * 1024 * 1024));

        var answer = await Api(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }))
            .ImportAsync([Celeste], Token);

        Assert.Equal(1, Assert.Single(answer).GameId);
    }

    [Fact]
    public async Task A_request_has_15_seconds()
    {
        var ended = new List<TimeSpan>();
        var handler = new FakeHandler(async request =>
        {
            var before = _clock.GetUtcNow();
            _clock.Advance(TimeSpan.FromSeconds(14.9));
            Assert.False(request.Token.IsCancellationRequested);
            _clock.Advance(TimeSpan.FromSeconds(0.1));
            ended.Add(_clock.GetUtcNow() - before);
            Assert.True(request.Token.IsCancellationRequested);
            return await Task.FromCanceled<HttpResponseMessage>(request.Token);
        });

        var failure = await Assert.ThrowsAsync<ApiException>(() => Api(handler).CheckAsync(Token));

        Assert.Equal(ApiFailure.Offline, failure.Kind);
        Assert.Equal(Enumerable.Repeat(TimeSpan.FromSeconds(15), 4), ended);
    }

    [Theory]
    [InlineData(429, ApiFailure.Limited)]
    [InlineData(502, ApiFailure.Server)]
    [InlineData(503, ApiFailure.Server)]
    [InlineData(504, ApiFailure.Server)]
    [InlineData(0, ApiFailure.Offline)]
    public async Task What_may_pass_is_repeated_three_times_each_later(int status, ApiFailure expected)
    {
        var handler = new FakeHandler(_ => status == 0 ? throw new HttpRequestException("No route.") : FakeHandler.Error(status));

        var failure = await Assert.ThrowsAsync<ApiException>(() => Api(handler).ImportAsync([Celeste], Token));

        Assert.Equal(expected, failure.Kind);
        Assert.Equal(4, handler.Requests.Count);
        Assert.Equal(3, _clock.Waits.Count);
        Assert.True(_clock.Waits[0] > TimeSpan.Zero && _clock.Waits[0] < _clock.Waits[1] && _clock.Waits[1] < _clock.Waits[2]);
    }

    [Fact]
    public async Task A_repeated_request_that_works_gives_its_answer()
    {
        var handler = FakeHandler.InOrder(
            () => throw new HttpRequestException("No route."), () => FakeHandler.Error(503), () => FakeHandler.Json(Imported));

        Assert.True(Assert.Single(await Api(handler).ImportAsync([Celeste], Token)).IsNew);
        Assert.Equal(3, handler.Requests.Count);
        Assert.Single(handler.Requests.Select(request => (request.Path, request.Body, request.Authorization)).Distinct());
    }

    [Fact]
    public async Task The_server_says_how_long_to_wait()
    {
        var date = (_clock.GetUtcNow() + TimeSpan.FromSeconds(42)).ToString("R");
        var handler = FakeHandler.InOrder(
            () => FakeHandler.Error(429, retryAfter: "31"), () => FakeHandler.Json(Imported));
        var dated = FakeHandler.InOrder(
            () => FakeHandler.Error(503, retryAfter: date), () => FakeHandler.Json(Imported));

        await Api(dated).ImportAsync([Celeste], Token);
        await Api(handler).ImportAsync([Celeste], Token);

        Assert.Equal([TimeSpan.FromSeconds(42), TimeSpan.FromSeconds(31)], _clock.Waits);
    }

    [Fact]
    public async Task The_wait_that_was_asked_for_is_in_the_failure()
    {
        var failure = await Assert.ThrowsAsync<ApiException>(
            () => Api(new FakeHandler(_ => FakeHandler.Error(429, retryAfter: "31"))).CheckAsync(Token));

        Assert.Equal(TimeSpan.FromSeconds(31), failure.RetryAfter);
    }

    [Theory]
    [InlineData(429)]
    [InlineData(503)]
    [InlineData(0)]
    public async Task Taking_the_key_is_never_repeated_by_itself(int status)
    {
        var handler = new FakeHandler(_ => status == 0 ? throw new HttpRequestException("Lost.") : FakeHandler.Error(status));

        await Assert.ThrowsAsync<ApiException>(() => Api(handler).TakeTokenAsync("device-code", Token));

        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task A_new_code_is_asked_again_only_when_the_server_cannot_have_made_one()
    {
        var unreachable = FakeHandler.InOrder(
            () => throw new HttpRequestException(HttpRequestError.ConnectionError), () => FakeHandler.Json(Started));
        var lost = FakeHandler.InOrder(
            () => throw new HttpRequestException(HttpRequestError.ResponseEnded), () => FakeHandler.Json(Started));

        Assert.Equal("BCDF-GHJK", (await Api(unreachable).StartPairingAsync("My PC", "linux", Token)).UserCode);
        await Assert.ThrowsAsync<ApiException>(() => Api(lost).StartPairingAsync("My PC", "linux", Token));

        Assert.Equal(2, unreachable.Requests.Count);
        Assert.Single(lost.Requests);
    }

    [Fact]
    public async Task A_pc_that_was_already_unlinked_counts_as_unlinked()
    {
        await Api(new FakeHandler(_ => FakeHandler.Error(401))).UnlinkAsync(Token);
        await Api(new FakeHandler(_ => FakeHandler.Error(404, "device_not_found"))).UnlinkAsync(Token);
    }

    [Fact]
    public async Task Stopping_is_not_a_failure_of_the_server()
    {
        using var stop = new CancellationTokenSource();
        var handler = new FakeHandler(async request =>
        {
            await stop.CancelAsync();
            await Task.Delay(Timeout.Infinite, request.Token);
            throw new InvalidOperationException("The request was not stopped.");
        });

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Api(handler).CheckAsync(stop.Token));

        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task No_failure_has_the_key_in_its_text()
    {
        Func<HttpResponseMessage>[] answers =
        [
            () => FakeHandler.Error(401), () => FakeHandler.Error(400, Key), () => FakeHandler.Json($"\"{Key}\""),
            () => throw new HttpRequestException("No route."),
        ];
        foreach (var answer in answers)
        {
            var failure = await Assert.ThrowsAsync<ApiException>(() => Api(new FakeHandler(_ => answer())).CheckAsync(Token));

            Assert.DoesNotContain(Key, failure.ToString());
            Assert.NotEqual(Key, failure.Code);
        }

        Assert.DoesNotContain("BCDF", new PairingStarted("secret-code", "BCDF-GHJK", 600, 5).ToString());
        Assert.DoesNotContain("secret-code", new PairingStarted("secret-code", "BCDF-GHJK", 600, 5).ToString());
    }

    /// <summary>A stream that does not know its length.</summary>
    private sealed class OneWayStream(byte[] content) : MemoryStream(content)
    {
        public override bool CanSeek => false;
    }
}
