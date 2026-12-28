using System.Net;
using System.Text.Json;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>The requests of the catalogue, Steam, the contact and the PCs.</summary>
public sealed class AccountApiTests
{
    private const string Game = """
        {"id":3,"title":"Celeste","description":"","genres":[],"releaseDate":null,"cardColor":"slate","status":"backlog","catalogId":null,
        "coverUrl":null,"createdAt":"2026-12-01T00:00:00Z","updatedAt":"2026-12-01T00:00:00Z",
        "playTime":{"minutes":null,"selectedSource":null,"sources":[]},"length":null,"hasOwnCover":false,"review":null}
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GameSphereApi Api(FakeHandler handler) => new(handler, ServerAddress.Default, () => "gsd_a", new ManualClock());

    private static JsonElement Body(FakeHandler handler, int request) => JsonDocument.Parse(handler.Requests[request].Body).RootElement;

    [Fact]
    public async Task A_game_is_added_with_the_names_of_the_server()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json(Game));

        await Api(handler).AddGameAsync(
            new NewGame("Celeste", "Climb.", ["platformer"], new DateOnly(2018, 1, 25), SiteCardColor.Slate, SiteGameStatus.Backlog, 5),
            Token);

        Assert.Equal("POST /api/library", $"{handler.Requests[0].Method} {handler.Requests[0].Path}");
        var body = Body(handler, 0);
        Assert.Equal("2018-01-25", body.GetProperty("releaseDate").GetString());
        Assert.Equal("slate", body.GetProperty("cardColor").GetString());
        Assert.Equal("backlog", body.GetProperty("status").GetString());
        Assert.Equal(5, body.GetProperty("catalogId").GetInt32());
    }

    [Fact]
    public async Task The_reads_and_changes_go_to_their_routes()
    {
        var handler = new FakeHandler(request => FakeHandler.Json(request.Uri.PathAndQuery switch
        {
            "/api/catalog/games?title=Ha%26des" =>
                """[{"id":1,"title":"Hades","description":"","genres":["rpg"],"releaseDate":"2020-09-17","coverUrl":"http://x"}]""",
            "/api/steam" => """{"isAvailable":true,"isLinked":true,"syncedAt":"2026-12-20T21:40:00Z","pendingGames":2}""",
            "/api/steam/games" =>
                """[{"appId":10,"name":"Celeste","minutes":5,"isInLibrary":false},{"appId":11,"name":" ","minutes":0,"isInLibrary":false}]""",
            "/api/steam/import" => """{"added":1,"skipped":0}""",
            "/api/devices" =>
                """[{"id":1,"name":"Sala","platform":"linux","createdAt":"2026-12-01T00:00:00Z","lastUsedAt":"2026-12-02T00:00:00Z"}]""",
            _ => Game,
        }));
        var api = Api(handler);

        Assert.Null(Assert.Single(await api.SearchCatalogAsync("Ha&des", Token)).CoverUrl);
        Assert.Equal(2, (await api.SteamAsync(Token)).PendingGames);
        // A game with no name to show is left out, not the whole list.
        Assert.Equal(10, Assert.Single(await api.SteamGamesAsync(Token)).AppId);
        Assert.Equal(1, (await api.ImportSteamAsync([10], Token)).Added);
        Assert.Equal("Sala", Assert.Single(await api.PcsAsync(Token)).Name);
        await api.ChooseSteamGameAsync(3, 10, Token);

        Assert.Equal(
            [
                "GET /api/catalog/games?title=Ha%26des", "GET /api/steam", "GET /api/steam/games", "POST /api/steam/import",
                "GET /api/devices", "PUT /api/steam/games/10/library/3",
            ],
            handler.Requests.Select(request => $"{request.Method} {request.Uri.PathAndQuery}"));
        Assert.Equal(10, Body(handler, 3).GetProperty("appIds")[0].GetInt32());
    }

    [Fact]
    public async Task A_message_is_sent_once_and_its_failure_is_told()
    {
        var handler = new FakeHandler(_ => FakeHandler.Error(503, "contact_unconfirmed"));

        var failure = await Assert.ThrowsAsync<ApiException>(
            () => Api(handler).SendContactAsync(new ContactMessage(ContactSubject.Save, 3, 9, "It does not work.", true), Token));

        Assert.Equal("contact_unconfirmed", failure.Code);
        var body = Body(handler, 0);
        Assert.Single(handler.Requests);
        Assert.Equal("save", body.GetProperty("subject").GetString());
        Assert.Equal((3, 9, true), (body.GetProperty("gameId").GetInt32(), body.GetProperty("saveId").GetInt32(),
            body.GetProperty("includeSave").GetBoolean()));
    }
}
