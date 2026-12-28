using System.Text.Json;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>The requests that change the library.</summary>
public sealed class EditApiTests
{
    private const string Game = """
        {"id":3,"title":"Celeste","description":"","genres":[],"releaseDate":null,"cardColor":"sea","status":"paused","catalogId":null,
        "coverUrl":null,"createdAt":"2026-12-01T00:00:00Z","updatedAt":"2026-12-01T00:00:00Z",
        "playTime":{"minutes":null,"selectedSource":null,"sources":[]},"length":null,"hasOwnCover":false,"review":null}
        """;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GameSphereApi Api(FakeHandler handler) => new(handler, ServerAddress.Default, () => "gsd_a", new ManualClock());

    [Fact]
    public async Task Changes_go_to_their_routes_with_the_names_of_the_server()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json(Game));
        var api = Api(handler);

        await api.SetStatusAsync(3, SiteGameStatus.Paused, Token);
        await api.SetColourAsync(3, SiteCardColor.Orange, Token);
        await api.SelectHoursAsync(3, SitePlayTimeSource.Steam, Token);
        await api.ImportHoursAsync(3, "hours.csv", [1], Token);

        Assert.Equal(
            ["PUT /api/library/3/status", "PUT /api/library/3/color", "PUT /api/library/3/hours/source", "POST /api/library/3/hours/import"],
            handler.Requests.Select(request => $"{request.Method} {request.Path}"));
        Assert.Equal("paused", JsonDocument.Parse(handler.Requests[0].Body).RootElement.GetProperty("status").GetString());
        Assert.Equal("orange", JsonDocument.Parse(handler.Requests[1].Body).RootElement.GetProperty("color").GetString());
        Assert.Equal("steam", JsonDocument.Parse(handler.Requests[2].Body).RootElement.GetProperty("source").GetString());
        Assert.Contains("name=file;", handler.Requests[3].Body);
    }

    [Fact]
    public async Task A_file_name_with_a_quote_is_sent()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json(Game));

        await Api(handler).ImportHoursAsync(3, "my \"hours\".csv", [1], Token);

        Assert.Contains("my _hours_.csv", Assert.Single(handler.Requests).Body);
    }

    [Theory]
    [InlineData("game_not_found", true)]
    [InlineData(null, false)]
    public async Task A_removal_of_what_is_already_gone_is_done(string? code, bool isDone)
    {
        var api = Api(new FakeHandler(_ => FakeHandler.Error(404, code)));

        var removal = api.RemoveGameAsync(3, Token);

        if (isDone)
        {
            await removal;
        }
        else
        {
            await Assert.ThrowsAsync<ApiException>(() => removal);
        }
    }
}
