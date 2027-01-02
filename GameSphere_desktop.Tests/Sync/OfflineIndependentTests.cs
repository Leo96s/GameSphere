using System.Globalization;
using System.Net;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Cases taken from the contract of the offline mode, points 5 to 13, with the real requests of the app.</summary>
public sealed class OfflineIndependentTests : IDisposable
{
    private readonly TemporaryData _data = new();
    private readonly ManualClock _clock = new();
    private readonly MemoryLog _log = new();

    public void Dispose() => _data.Dispose();

    private Outbox Open() => new(_data.Folder, _log);

    private static string Game(int id) => $$"""
        {"id":{{id}},"title":"G","genres":[],"cardColor":"sea","status":"playing","createdAt":"2026-01-01T00:00:00Z",
        "updatedAt":"2026-01-01T00:00:00Z","playTime":{"sources":[]},"hasOwnCover":false}
        """;

    private static DateTimeOffset? ChangedAt(SentRequest request) => request.Uri.Query.StartsWith("?changedAt=", StringComparison.Ordinal)
        ? DateTimeOffset.Parse(Uri.UnescapeDataString(request.Uri.Query[11..]), CultureInfo.InvariantCulture)
        : null;

    private static HttpResponseMessage Dated(HttpResponseMessage response, DateTimeOffset date)
    {
        response.Headers.Date = date;
        return response;
    }

    private static bool IsChange(SentRequest request) => request.Path.StartsWith("/api/library/", StringComparison.Ordinal);

    private static int IdOf(SentRequest request) => int.Parse(request.Path.Split('/')[3], CultureInfo.InvariantCulture);

    private GameSphereApi Api(FakeHandler server) => new(server, ServerAddress.Default, () => new string('a', 43), _clock);

    private static Task<SiteGame?> Send(GameSphereApi api, Outbox outbox, int game, ChangeField field) =>
        ChangeSending.SendAsync(api, outbox, game, field, false, CancellationToken.None);

    private Task SendAll(GameSphereApi api, Outbox outbox) => new OutboxSender(
        api, new LocalState(_data.Folder, _log), outbox, new DeviceKey(new MemoryKeyStore(), ServerAddress.Default, _log), _log)
        .RunAsync(CancellationToken.None);

    private PendingChange Status(SiteGameStatus status, int game = 1) => PendingChange.Status(game, "Hades", status, _clock.GetUtcNow());

    [Fact]
    public async Task Every_change_is_in_the_file_before_its_request_with_the_url_and_body_the_server_takes()
    {
        var at = _clock.GetUtcNow();
        PendingChange[] changes =
        [
            PendingChange.Status(1, "Hades", SiteGameStatus.Paused, at),
            PendingChange.Colour(1, "Hades", SiteCardColor.Red, at),
            PendingChange.Review(1, "Hades", 7, "Bom, é.", at),
            PendingChange.Review(1, "Hades", null, null, at),
            PendingChange.Hours(1, "Hades", 600, at),
            PendingChange.Source(1, "Hades", SitePlayTimeSource.Manual, at),
        ];
        (string Method, string Path, string Body)[] expected =
        [
            ("PUT", "status", """{"status":"paused"}"""),
            ("PUT", "color", """{"color":"red"}"""),
            ("PUT", "review", """{"score":7,"text":"Bom, \u00E9."}"""),
            ("DELETE", "review", ""),
            ("PUT", "hours", """{"minutes":600}"""),
            ("PUT", "hours/source", """{"source":"manual"}"""),
        ];
        var outbox = Open();
        var file = "";
        var server = new FakeHandler(request =>
        {
            file = File.ReadAllText(_data.Folder.FilePath("outbox.json"));
            return Dated(FakeHandler.Json(Game(1)), _clock.GetUtcNow());
        });
        var api = Api(server);

        for (var i = 0; i < changes.Length; i++)
        {
            outbox.QueueChange(changes[i]);
            await Send(api, outbox, 1, changes[i].Field);

            Assert.Contains(changes[i].Id.ToString(), file);
            var sent = server.Requests[^1];
            Assert.Equal((expected[i].Method, $"/api/library/1/{expected[i].Path}", expected[i].Body),
                (sent.Method.Method, sent.Path, sent.Body));
            Assert.Equal("?changedAt=2026-12-23T10%3A00%3A00.0000000%2B00%3A00", sent.Uri.Query);
            Assert.Empty(Open().Changes);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_app_killed_in_the_middle_of_a_request_sends_it_again_with_the_same_time(bool wasApplied)
    {
        var applied = new List<DateTimeOffset?>();
        var isDead = true;
        var arrived = new TaskCompletionSource();
        var server = new FakeHandler(request =>
        {
            if (!IsChange(request))
            {
                return Task.FromResult(Dated(FakeHandler.Json("""{"id":1,"name":"PC","account":{"username":"a"}}"""), _clock.GetUtcNow()));
            }

            if (!isDead || wasApplied)
            {
                applied.Add(ChangedAt(request));
            }

            if (isDead)
            {
                arrived.TrySetResult();
                return new TaskCompletionSource<HttpResponseMessage>().Task;
            }

            return Task.FromResult(Dated(FakeHandler.Json(Game(1)), _clock.GetUtcNow()));
        });
        var made = _clock.GetUtcNow();
        var first = Open();
        first.QueueChange(Status(SiteGameStatus.Paused));
        _ = Send(Api(server), first, 1, ChangeField.Status);
        await arrived.Task;

        isDead = false;
        _clock.Advance(TimeSpan.FromHours(3));
        var second = Open();
        await SendAll(Api(server), second);

        Assert.Equal(wasApplied ? 2 : 1, applied.Count);
        Assert.All(applied, at => Assert.Equal(made, at));
        Assert.Empty(Open().Changes);
        Assert.Empty(second.Lost);
    }

    [Theory]
    [InlineData(500)]
    [InlineData(429)]
    [InlineData(0)]
    public async Task No_server_keeps_the_change_and_it_goes_later_once(int status)
    {
        var isDown = true;
        var server = new FakeHandler(_ => !isDown ? Dated(FakeHandler.Json(Game(1)), _clock.GetUtcNow())
            : status == 0 ? throw new HttpRequestException("lost") : FakeHandler.Error(status));
        var api = Api(server);
        var outbox = Open();
        outbox.QueueChange(Status(SiteGameStatus.Paused));

        await Assert.ThrowsAsync<ApiException>(() => Send(api, outbox, 1, ChangeField.Status));
        Assert.Single(Open().Changes);
        Assert.Empty(outbox.Lost);

        isDown = false;
        var before = server.Requests.Count;
        await SendAll(api, outbox);
        await SendAll(api, outbox);

        Assert.Equal(before + 1, server.Requests.Count);
        Assert.Empty(Open().Changes);
    }

    [Theory]
    [InlineData(200)]
    [InlineData(409)]
    [InlineData(0)]
    public async Task A_newer_change_made_while_the_older_is_sent_is_not_lost(int answerOfOlder)
    {
        var held = new TaskCompletionSource<int>();
        var arrived = new TaskCompletionSource();
        var isFirst = true;
        var isDown = false;
        var bodies = new List<string>();
        var server = new FakeHandler(async request =>
        {
            var status = 200;
            if (isFirst)
            {
                isFirst = false;
                arrived.TrySetResult();
                status = await held.Task;
                isDown = status == 0;
            }

            if (isDown)
            {
                throw new HttpRequestException("cut");
            }

            if (status == 200)
            {
                bodies.Add(request.Body);
            }

            return Dated(status == 200 ? FakeHandler.Json(Game(1)) : FakeHandler.Error(status, "change_outdated"), _clock.GetUtcNow());
        });
        var api = Api(server);
        var outbox = Open();
        outbox.QueueChange(Status(SiteGameStatus.Paused));
        var sending = Send(api, outbox, 1, ChangeField.Status);
        await arrived.Task;
        _clock.Advance(TimeSpan.FromSeconds(2));
        var newer = Status(SiteGameStatus.Finished);
        outbox.QueueChange(newer);
        held.SetResult(answerOfOlder);
        try
        {
            await sending;
        }
        catch (ApiException)
        {
        }

        // After a 200 the screen sends it at once; here the next round does.
        Assert.Equal(newer.Id, Assert.Single(Open().Changes).Id);
        isDown = false;
        await SendAll(api, outbox);

        Assert.Empty(Open().Changes);
        Assert.Equal("""{"status":"finished"}""", bodies[^1]);
        Assert.Empty(outbox.Lost);
    }

    [Fact]
    public async Task A_conflict_is_told_once_survives_restarts_and_is_dismissed()
    {
        var server = new FakeHandler(_ => Dated(FakeHandler.Error(409, "change_outdated"), _clock.GetUtcNow()));
        var outbox = Open();
        outbox.QueueChange(Status(SiteGameStatus.Paused));
        await SendAll(Api(server), outbox);
        var asked = server.Requests.Count;
        await SendAll(Api(server), outbox);
        await SendAll(Api(server), Open());

        Assert.Equal(asked, server.Requests.Count);
        Assert.Equal(new LostChange(1, "Hades", ChangeField.Status, "change_outdated"), Assert.Single(Open().Lost));
        Assert.Empty(Open().Changes);
        Open().DismissLost();
        Assert.Empty(Open().Lost);
    }

    [Fact]
    public async Task A_game_removed_on_the_site_is_told_and_does_not_stop_the_others()
    {
        var server = new FakeHandler(request => Dated(
            IdOf(request) == 1 ? FakeHandler.Error(404, "game_not_found") : FakeHandler.Json(Game(2)), _clock.GetUtcNow()));
        var outbox = Open();
        outbox.QueueChange(Status(SiteGameStatus.Paused));
        outbox.QueueChange(PendingChange.Hours(1, "Hades", 5, _clock.GetUtcNow()));
        outbox.QueueChange(Status(SiteGameStatus.Paused, game: 2));

        await SendAll(Api(server), outbox);

        Assert.Empty(Open().Changes);
        Assert.Equal("game_not_found", Assert.Single(Open().Lost).Code);
    }

    [Theory]
    [InlineData(3600)]
    [InlineData(-3600)]
    public async Task A_change_that_waited_with_a_wrong_clock_says_the_true_time(int behindSeconds)
    {
        var behind = TimeSpan.FromSeconds(behindSeconds);
        var said = new List<DateTimeOffset?>();
        var server = new FakeHandler(request =>
        {
            if (IsChange(request))
            {
                said.Add(ChangedAt(request));
            }

            return Dated(FakeHandler.Json(IsChange(request) ? Game(1) : """{"id":1,"name":"PC","account":{"username":"a"}}"""),
                _clock.GetUtcNow() + behind);
        });
        var made = _clock.GetUtcNow();
        Open().QueueChange(Status(SiteGameStatus.Paused));
        _clock.Advance(TimeSpan.FromMinutes(30));

        await SendAll(Api(server), Open());

        var at = Assert.Single(said)!.Value;
        Assert.InRange(at - (made + behind), TimeSpan.FromSeconds(-2), TimeSpan.FromSeconds(2));
    }

    // Made just now with a slow clock, against a site change that is older in truth but "newer" by this PC.
    [Theory]
    [InlineData(3600)]
    [InlineData(-3600)]
    public async Task A_fresh_change_with_a_wrong_clock_is_compared_by_the_true_time(int behindSeconds)
    {
        var behind = TimeSpan.FromSeconds(behindSeconds);
        var stored = _clock.GetUtcNow() + behind - TimeSpan.FromMinutes(5);
        var accepted = new List<DateTimeOffset>();
        var server = new FakeHandler(request =>
        {
            var now = _clock.GetUtcNow() + behind;
            var at = ChangedAt(request)!.Value < now ? ChangedAt(request)!.Value : now;
            if (at < stored)
            {
                return Dated(FakeHandler.Error(409, "change_outdated"), now);
            }

            accepted.Add(at);
            return Dated(FakeHandler.Json(Game(1)), now);
        });
        var outbox = Open();
        outbox.QueueChange(Status(SiteGameStatus.Paused));

        await Send(Api(server), outbox, 1, ChangeField.Status);

        Assert.InRange(accepted[^1] - (_clock.GetUtcNow() + behind), TimeSpan.FromSeconds(-2), TimeSpan.FromSeconds(2));
        Assert.Empty(outbox.Lost);
        Assert.Empty(outbox.Changes);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(-8)]
    public async Task A_clock_wrong_by_less_than_ten_seconds_is_left_alone(int behindSeconds)
    {
        var server = new FakeHandler(request => Dated(
            FakeHandler.Json(IsChange(request) ? Game(1) : """{"id":1,"name":"PC","account":{"username":"a"}}"""),
            _clock.GetUtcNow() + TimeSpan.FromSeconds(behindSeconds)));
        var made = _clock.GetUtcNow();
        Open().QueueChange(Status(SiteGameStatus.Paused));
        _clock.Advance(TimeSpan.FromMinutes(30));

        await SendAll(Api(server), Open());

        Assert.Equal(made, ChangedAt(server.Requests.Single(IsChange)));
    }

    [Fact]
    public void The_waiting_count_and_date_leave_out_the_session_of_the_open_game()
    {
        var outbox = Open();
        var now = _clock.GetUtcNow();
        Assert.Equal((0, (DateTimeOffset?)null), outbox.Waiting);
        outbox.Record(Guid.NewGuid(), Guid.NewGuid(), now.AddDays(-2), 30, isOpen: true);
        Assert.Equal((0, (DateTimeOffset?)null), outbox.Waiting);
        outbox.Record(Guid.NewGuid(), Guid.NewGuid(), now.AddHours(-2), 30, isOpen: false);
        outbox.QueueChange(Status(SiteGameStatus.Paused));
        outbox.QueueChange(Status(SiteGameStatus.Finished));

        Assert.Equal((2, (DateTimeOffset?)now.AddHours(-2)), outbox.Waiting);
    }

    [Fact]
    public async Task What_is_held_is_not_sent_until_released_and_the_newer_value_of_now_wins()
    {
        var server = new FakeHandler(request => Dated(
            FakeHandler.Json(IsChange(request) ? Game(IdOf(request)) : """{"id":1,"name":"PC","account":{"username":"a"}}"""), _clock.GetUtcNow()));
        var outbox = Open();
        outbox.QueueChange(Status(SiteGameStatus.Paused));
        outbox.QueueChange(PendingChange.Hours(1, "Hades", 5, _clock.GetUtcNow()));
        outbox.Hold();
        await SendAll(Api(server), outbox);
        Assert.Empty(server.Requests);
        Assert.Equal(2, Open().HeldCount);

        _clock.Advance(TimeSpan.FromMinutes(1));
        outbox.QueueChange(Status(SiteGameStatus.Finished));
        outbox.Release();
        await SendAll(Api(server), outbox);

        Assert.Equal(
            ["""{"minutes":5}""", """{"status":"finished"}"""],
            server.Requests.Where(IsChange).Select(request => request.Body));
        Assert.Empty(Open().Changes);
    }

    [Fact]
    public void A_queue_of_dev_keeps_everything_and_gains_no_key_until_a_change_exists()
    {
        var path = _data.Folder.FilePath("outbox.json");
        var (session, game) = (Guid.NewGuid(), Guid.NewGuid());
        File.WriteAllText(path, $$"""
            {"version":1,"sessions":[{"key":"{{session}}","game":"{{game}}","startedAt":"2026-12-20T10:00:00+00:00","minutes":40,
            "sentMinutes":10,"isOpen":true,"isHeld":false}],"saves":[],"reports":[{"session":"{{session}}","game":"{{game}}","minutes":40,
            "unlocked":[],"awaitsSave":false}]}
            """);

        var outbox = Open();

        Assert.Equal((40, 10, false), outbox.Sessions.Select(found => (found.Minutes, found.SentMinutes, found.IsOpen)).Single());
        Assert.Empty(outbox.Changes);
        Assert.Empty(outbox.Lost);
        outbox.Record(Guid.NewGuid(), game, _clock.GetUtcNow(), 3, isOpen: false);
        Assert.DoesNotContain("\"changes\"", File.ReadAllText(path));
        Assert.DoesNotContain("\"lost\"", File.ReadAllText(path));
    }

    [Theory]
    [InlineData("""{"id":"6f2b0c0e-0000-0000-0000-000000000001","gameId":"x","title":"A","field":"status","value":"Paused"}""")]
    [InlineData("""{"id":"6f2b0c0e-0000-0000-0000-000000000001","gameId":1,"title":"A","field":"status","value":"Paused","madeAt":"soon"}""")]
    [InlineData("""{"id":"6f2b0c0e-0000-0000-0000-000000000001","gameId":1,"title":"A","field":"hours","madeAt":"2026-12-20T10:00:00+00:00"}""")]
    [InlineData("null")]
    public void One_damaged_change_loses_only_itself(string damaged)
    {
        var path = _data.Folder.FilePath("outbox.json");
        var first = Open();
        first.Record(Guid.NewGuid(), Guid.NewGuid(), _clock.GetUtcNow(), 3, isOpen: false);
        first.QueueChange(Status(SiteGameStatus.Paused));
        File.WriteAllText(path, File.ReadAllText(path).Replace("\"changes\":[", $"\"changes\":[{damaged},", StringComparison.Ordinal));

        var outbox = Open();

        Assert.Single(outbox.Sessions);
        Assert.Equal("Paused", Assert.Single(outbox.Changes).Value);
    }
}
