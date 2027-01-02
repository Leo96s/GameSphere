using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>What the review of the offline mode found: refusals, the clock, failed writes and failing servers.</summary>
public sealed class OfflineFixTests : IDisposable
{
    private readonly TemporaryData _data = new();
    private readonly ManualClock _clock = new();
    private readonly MemoryLog _log = new();

    public void Dispose() => _data.Dispose();

    private Outbox Open() => new(_data.Folder, _log);

    private GameSphereApi Api(FakeHandler server) => new(server, ServerAddress.Default, () => new string('a', 43), _clock);

    private OutboxSender Sender(GameSphereApi api, Outbox outbox, LocalState? state = null) => new(
        api, state ?? new LocalState(_data.Folder, _log), outbox,
        new DeviceKey(new MemoryKeyStore(), ServerAddress.Default, _log), _log);

    private Task<SiteGame?> Send(GameSphereApi api, Outbox outbox, ChangeField field) =>
        ChangeSending.SendAsync(api, outbox, 1, field, false, CancellationToken.None);

    private PendingChange Status(int game = 1) => PendingChange.Status(game, "Hades", SiteGameStatus.Paused, _clock.GetUtcNow());

    private const string Game = """
        {"id":1,"title":"G","genres":[],"cardColor":"sea","status":"playing","createdAt":"2026-01-01T00:00:00Z",
        "updatedAt":"2026-01-01T00:00:00Z","playTime":{"sources":[]},"hasOwnCover":false}
        """;

    // The clock of the site is ahead of that of this PC by this much.
    private HttpResponseMessage Dated(HttpResponseMessage response, TimeSpan ahead = default)
    {
        response.Headers.Date = _clock.GetUtcNow() + ahead;
        return response;
    }

    private static DateTimeOffset ChangedAt(SentRequest request) =>
        DateTimeOffset.Parse(Uri.UnescapeDataString(request.Uri.Query[11..]), CultureInfo.InvariantCulture);

    [Fact]
    public async Task A_removed_game_tells_each_of_its_changes_when_the_screen_tells_only_one()
    {
        var outbox = Open();
        outbox.QueueChange(Status());
        outbox.QueueChange(PendingChange.Hours(1, "Hades", 5, _clock.GetUtcNow()));
        var api = Api(new FakeHandler(_ => Dated(FakeHandler.Error(404, "game_not_found"))));

        await Assert.ThrowsAsync<ApiException>(() => Send(api, outbox, ChangeField.Status));

        Assert.Empty(outbox.Changes);
        Assert.Equal(ChangeField.Hours, Assert.Single(outbox.Lost).Field);
    }

    [Theory]
    [InlineData(404, "<html>Not found</html>")]
    [InlineData(403, "")]
    [InlineData(408, "<html>Timeout</html>")]
    [InlineData(400, "<html>Bad request</html>")]
    [InlineData(409, """{"code":"something_of_a_proxy"}""")]
    public async Task A_refusal_that_is_not_of_the_site_keeps_the_change(int status, string body)
    {
        var outbox = Open();
        outbox.QueueChange(Status());
        var api = Api(new FakeHandler(_ => Dated(FakeHandler.Json(body, (HttpStatusCode)status))));

        var summary = await Sender(api, outbox).RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ApiFailure.Server, summary.Failure);
        Assert.Single(outbox.Changes);
        Assert.Empty(outbox.Lost);
    }

    [Fact]
    public async Task A_request_that_the_site_does_not_accept_leaves_the_queue()
    {
        var outbox = Open();
        outbox.QueueChange(Status());
        var api = Api(new FakeHandler(_ => Dated(FakeHandler.Json("""{"message":"The request is invalid."}""", HttpStatusCode.BadRequest))));

        await Sender(api, outbox).RunAsync(TestContext.Current.CancellationToken);

        Assert.Empty(outbox.Changes);
        Assert.Single(outbox.Lost);
    }

    [Fact]
    public async Task The_correction_known_when_a_change_was_made_is_the_one_sent()
    {
        var ahead = TimeSpan.FromHours(1);
        var server = new FakeHandler(_ => Dated(FakeHandler.Json("""{"id":1,"name":"PC","account":{"username":"a"}}"""), ahead));
        var api = Api(server);
        var outbox = Open();
        _ = Sender(api, outbox);
        await api.CheckAsync(TestContext.Current.CancellationToken);
        var made = _clock.GetUtcNow();
        outbox.QueueChange(Status());

        // The app starts again with the clock of the PC put right.
        var later = new FakeHandler(_ => Dated(FakeHandler.Json(Game), TimeSpan.Zero));
        await Send(Api(later), Open(), ChangeField.Status);

        Assert.Equal(made + ahead, ChangedAt(Assert.Single(later.Requests)));
    }

    [Fact]
    public async Task Changes_go_in_the_order_they_were_made_whatever_the_clock_said()
    {
        var outbox = Open();
        outbox.QueueChange(PendingChange.Hours(1, "Hades", 5, _clock.GetUtcNow()));
        // The clock was put back between the two.
        outbox.QueueChange(PendingChange.Source(1, "Hades", SitePlayTimeSource.Manual, _clock.GetUtcNow().AddHours(-1)));
        var server = new FakeHandler(_ => Dated(FakeHandler.Json(Game)));

        await Sender(Api(server), outbox).RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(["/api/library/1/hours", "/api/library/1/hours/source"], server.Requests.Select(request => request.Path));
    }

    [Fact]
    public async Task A_correction_in_use_is_kept_until_the_difference_is_clearly_gone()
    {
        var ahead = TimeSpan.Zero;
        var server = new FakeHandler(request => Dated(
            FakeHandler.Json(request.Path == "/api/devices/current"
                ? """{"id":1,"name":"PC","account":{"username":"a"}}"""
                : Game.Replace("\"id\":1", $"\"id\":{request.Path.Split('/')[3]}", StringComparison.Ordinal)),
            ahead));
        var api = Api(server);
        var outbox = Open();
        var seen = new List<double>();
        foreach (var seconds in new[] { 12, 9, 11, 8, 2, 9 })
        {
            ahead = TimeSpan.FromSeconds(seconds);
            await api.CheckAsync(TestContext.Current.CancellationToken);
            // Each of another game, so that the date of one says nothing of the next.
            var id = seen.Count + 1;
            outbox.QueueChange(Status(id));
            await ChangeSending.SendAsync(api, outbox, id, ChangeField.Status, false, TestContext.Current.CancellationToken);
            seen.Add((ChangedAt(server.Requests[^1]) - _clock.GetUtcNow()).TotalSeconds);
        }

        Assert.Equal([12, 12, 12, 12, 0, 0], seen);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_change_is_never_dated_before_what_the_site_dated_itself(bool isSteam)
    {
        var ahead = TimeSpan.FromSeconds(9);
        var server = new FakeHandler(_ => Dated(FakeHandler.Json(Game), ahead));
        var api = Api(server);
        var token = TestContext.Current.CancellationToken;
        if (isSteam)
        {
            await api.ChooseSteamGameAsync(1, 5, token);
        }
        else
        {
            await api.ImportHoursAsync(1, "a.csv", [1], token);
        }

        var dated = _clock.GetUtcNow() + ahead;
        var outbox = Open();
        outbox.QueueChange(PendingChange.Hours(1, "Hades", 5, _clock.GetUtcNow()));
        await Send(api, outbox, ChangeField.Hours);

        Assert.Equal(dated.AddSeconds(1), ChangedAt(server.Requests[^1]));
    }

    [Fact]
    public void A_write_that_failed_is_said_and_tried_again()
    {
        var outbox = Open();
        var blocked = Directory.CreateDirectory(_data.Folder.FilePath("outbox.json"));

        Assert.False(outbox.QueueChange(Status()));
        Assert.Single(outbox.Changes);

        blocked.Delete();
        outbox.WriteAgain();

        Assert.False(outbox.IsUnwritten);
        Assert.Single(Open().Changes);
    }

    // One game of this PC, which is the game 1 of the site.
    private LocalState OneGame()
    {
        var state = new LocalState(_data.Folder, _log);
        state.Merge([new FoundGame("Hades", GameStore.Steam, "/games/hades", 5, 0, false)]);
        state.Save();
        var path = _data.Folder.FilePath("state.json");
        var saved = JsonNode.Parse(File.ReadAllText(path))!;
        var game = saved["games"]![0]!;
        (game["status"], game["gameId"]) = ("inLibrary", 1);
        File.WriteAllText(path, saved.ToJsonString());
        return new LocalState(_data.Folder, _log);
    }

    [Fact]
    public async Task A_session_of_a_fast_clock_says_when_it_was_played_by_that_of_the_site()
    {
        var behind = TimeSpan.FromMinutes(-10);
        var server = new FakeHandler(request => Dated(
            FakeHandler.Json(request.Path.Contains("/sessions/", StringComparison.Ordinal)
                ? """{"unlocked":[]}"""
                : """{"id":1,"name":"PC","account":{"username":"a"}}"""), behind));
        var state = OneGame();
        var outbox = Open();
        var started = _clock.GetUtcNow().AddMinutes(-3);
        var key = Guid.NewGuid();
        outbox.Record(key, state.Games.Single().Id, started, 2, isOpen: true);
        var sender = Sender(Api(server), outbox, state);

        await sender.RunAsync(TestContext.Current.CancellationToken);
        outbox.Record(key, state.Games.Single().Id, started, 3, isOpen: false);
        await sender.RunAsync(TestContext.Current.CancellationToken);

        var reports = server.Requests.Where(request => request.Path.Contains("/sessions/", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, reports.Count);
        Assert.All(reports, report => Assert.Contains((started + behind).ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture), report.Body));
    }

    [Fact]
    public async Task A_copy_that_arrived_is_known_with_a_wrong_clock()
    {
        // The PC is an hour ahead: what the site dates is "before" the copy, by this clock.
        var behind = TimeSpan.FromHours(-1);
        var uploaded = _clock.GetUtcNow() + behind + TimeSpan.FromMinutes(1);
        var server = new FakeHandler(request => Dated(
            FakeHandler.Json($$"""[{"id":1,"version":1,"fileName":"a.sav","sizeBytes":3,"uploadedAt":"{{uploaded:O}}"}]"""), behind));
        var state = OneGame();
        var outbox = Open();
        outbox.QueueSave(state.Games.Single().Id, "a.sav", [1, 2, 3], _clock.GetUtcNow(), null, null);
        outbox.MarkTried(outbox.Saves.Single().Id, true);

        await Sender(Api(server), outbox, state).RunAsync(TestContext.Current.CancellationToken);

        Assert.Empty(outbox.Saves);
        Assert.Equal(HttpMethod.Get, Assert.Single(server.Requests).Method);
    }

    [Fact]
    public async Task A_change_that_always_fails_does_not_stop_the_rest()
    {
        var server = new FakeHandler(request => Dated(
            request.Path.EndsWith("/status", StringComparison.Ordinal) ? FakeHandler.Error(500)
            : request.Path.Contains("/sessions/", StringComparison.Ordinal) ? FakeHandler.Json("""{"unlocked":[]}""")
            : FakeHandler.Json(Game)));
        var state = OneGame();
        var outbox = Open();
        outbox.QueueChange(Status());
        outbox.QueueChange(PendingChange.Colour(1, "Hades", SiteCardColor.Red, _clock.GetUtcNow()));
        outbox.Record(Guid.NewGuid(), state.Games.Single().Id, _clock.GetUtcNow(), 2, isOpen: false);

        var summary = await Sender(Api(server), outbox, state).RunAsync(TestContext.Current.CancellationToken);

        Assert.Equal(ApiFailure.Server, summary.Failure);
        Assert.Equal(ChangeField.Status, Assert.Single(outbox.Changes).Field);
        Assert.Empty(outbox.Sessions);
    }

    [Fact]
    public void What_is_held_is_said_to_be_more_than_hours_and_saves()
    {
        foreach (var (texts, changes, matches) in new[]
        {
            (new Texts(Language.English), "changes", "matches"),
            (new Texts(Language.Portuguese), "mudanças", "partidas"),
        })
        {
            foreach (var key in new[] { TextKey.HeldBody, TextKey.DeleteHeldBody })
            {
                Assert.Contains(changes, texts[key]);
                Assert.Contains(matches, texts[key]);
            }
        }
    }
}
