using System.Text.Json;
using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Tracking;

namespace GameSphere_desktop.Tests.RocketLeague;

public sealed class RocketLeagueQueueIndependentTests
{
    private static MatchResult Match() => new(
        Guid.NewGuid(), new DateTimeOffset(2026, 12, 23, 9, 0, 0, TimeSpan.Zero), true, false, 1, 2, 0, 0, 0, 3, 100, 11,
        new Dictionary<string, int> { ["Goal"] = 1 });

    // The file of the queue as version 0.2.0 reads it: it has no matches.
    private sealed record OldFile(int Version, List<PendingSession>? Sessions, List<PendingSave>? Saves, List<SessionReport>? Reports);

    [Fact]
    public async Task A_queue_with_matches_is_still_read_without_that_field()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Outbox.QueueMatch(desk.Game.Id, Match());

        var bytes = File.ReadAllBytes(desk.Data.Folder.FilePath("outbox.json"));
        var old = JsonSerializer.Deserialize<OldFile>(
            bytes, new JsonSerializerOptions(JsonSerializerDefaults.Web) { RespectNullableAnnotations = true, TypeInfoResolver = TestJson.Web.TypeInfoResolver });

        Assert.Equal(1, old!.Version);
        Assert.NotNull(old.Sessions);
        Assert.NotNull(old.Saves);
        Assert.NotNull(old.Reports);
        using var document = JsonDocument.Parse(bytes);
        Assert.Contains(document.RootElement.EnumerateObject(), property => property.Name == "matches");
    }

    [Fact]
    public async Task A_match_alone_in_the_queue_is_sent_again_without_anything_else_happening()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        var isDown = true;
        var bodies = new List<string>();
        desk.Site = request =>
        {
            bodies.Add(request.Body);
            return isDown ? FakeHandler.Error(503) : FakeHandler.Json("""{"unlocked":[]}""");
        };
        var match = Match();

        desk.Work.Queue(desk.Game.Id, match);
        await desk.IdleAsync();
        Assert.Single(desk.Outbox.Matches);
        isDown = false;
        for (var i = 0; i < 200 && desk.Outbox.Matches.Count > 0; i++)
        {
            await desk.TickAsync(60);
            await desk.IdleAsync();
        }

        Assert.Empty(desk.Outbox.Matches);
        using var body = JsonDocument.Parse(bodies[^1]);
        string[] allowed =
            ["key", "endedAt", "won", "overtime", "goals", "shots", "assists", "saves", "demos", "touches", "score", "playlist", "feats", "left"];
        Assert.All(body.RootElement.EnumerateObject(), property => Assert.Contains(property.Name, allowed));
    }

    [Theory]
    [InlineData(400, "not_rocket_league", 0)]
    [InlineData(404, "game_not_found", 0)]
    [InlineData(429, null, 1)]
    [InlineData(500, null, 1)]
    public async Task What_the_server_answers_decides_if_the_match_stays(int status, string? code, int left)
    {
        using var desk = await BackgroundDesk.CreateAsync();
        desk.Site = _ => code is null ? FakeHandler.Error(status) : FakeHandler.Error(status, code);
        desk.Outbox.QueueMatch(desk.Game.Id, Match());

        await desk.Work.SendAsync();

        Assert.Equal(left, desk.Outbox.Matches.Count);
    }

    [Fact]
    public async Task A_match_from_an_earlier_link_waits_until_the_person_says()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        var sent = 0;
        desk.Site = _ =>
        {
            sent++;
            return FakeHandler.Json("""{"unlocked":[]}""");
        };
        desk.Outbox.QueueMatch(desk.Game.Id, Match());
        desk.Outbox.Hold();

        await desk.Work.SendAsync();

        Assert.Equal(0, sent);
        var pending = Assert.Single(desk.Work.Pending);
        Assert.Equal((1, true), (pending.Matches, pending.IsHeld));
        Assert.Equal(1, desk.Work.HeldCount);
    }
}
