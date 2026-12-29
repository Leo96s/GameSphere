using System.Net;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>The requests of the hours of the stores, as the site takes them.</summary>
public sealed class StoreRequestsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Each_request_goes_with_the_key_of_the_pc_to_its_address()
    {
        var site = new FakeHandler(request => request.Method.Method switch
        {
            "POST" => FakeHandler.Json("""{"updated":2}"""),
            "PUT" => FakeHandler.Json("""{"minutes":700,"selectedSource":"Epic","sources":[]}"""),
            _ => new HttpResponseMessage(HttpStatusCode.NoContent),
        });
        Assert.True(ServerAddress.TryParse("https://games.example.com", out var address));
        var api = new GameSphereApi(site, address, () => FakeLibrary.Key, new ManualClock());

        Assert.Equal(2, await api.SyncSteamAsync(Token));
        Assert.Equal(700, (await api.SendStoreHoursAsync(7, "epic", 650, Token)).Minutes);
        await api.RemoveEpicHoursAsync(Token);
        await api.SendOfficialSteamHoursAsync(7, 620, 90, Token);

        Assert.Equal(
            ["POST /api/steam/sync ", """PUT /api/library/7/store-hours {"store":"epic","minutes":650}""",
                "DELETE /api/library/store-hours/epic ",
                """PUT /api/library/7/store-hours {"store":"steam-official","steamAppId":620,"minutes":90}"""],
            site.Requests.Select(request => $"{request.Method} {request.Path} {request.Body}"));
        Assert.All(site.Requests, request => Assert.Equal($"Device {FakeLibrary.Key}", request.Authorization));
    }

    [Fact]
    public async Task An_import_of_the_hours_whose_answer_was_lost_is_not_repeated_without_being_known()
    {
        var site = new FakeHandler(_ => FakeHandler.Error(500));
        Assert.True(ServerAddress.TryParse("https://games.example.com", out var address));
        IStoreSite api = new GameSphereApi(site, address, () => FakeLibrary.Key, new ManualClock());

        await Assert.ThrowsAsync<ApiException>(() => api.ImportAsync([new GameToImport("Alan Wake", null, null, null)], Token));

        Assert.Single(site.Requests);
    }
}
