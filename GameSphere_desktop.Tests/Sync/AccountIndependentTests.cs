using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Malformed or huge answers of the account routes, and what is never sent twice. Contract A1 and A9 to A13.</summary>
public sealed class AccountIndependentTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GameSphereApi Api(FakeHandler handler) => new(handler, ServerAddress.Default, () => "gsd_a", new ManualClock());

    private static Task Call(GameSphereApi api, string what) => what switch
    {
        "catalog" => api.SearchCatalogAsync("a", Token),
        "add" => api.AddGameAsync(new NewGame("A", "", [], null, SiteCardColor.Slate, SiteGameStatus.Backlog, null), Token),
        "steam" => api.SteamAsync(Token),
        "games" => api.SteamGamesAsync(Token),
        "import" => api.ImportSteamAsync([1], Token),
        _ => api.PcsAsync(Token),
    };

    private static string Many(int count, Func<int, string> item) => "[" + string.Join(',', Enumerable.Range(1, count).Select(item)) + "]";

    [Theory]
    [InlineData("catalog", "<html></html>")]
    [InlineData("catalog", "null")]
    [InlineData("catalog", """[null]""")]
    [InlineData("catalog", """[{"id":1,"title":"A","genres":null}]""")]
    [InlineData("add", "{}")]
    [InlineData("add", "[]")]
    [InlineData("steam", """{"isAvailable":true,"isLinked":true,"pendingGames":-1}""")]
    [InlineData("steam", "")]
    [InlineData("games", """{"appId":1}""")]
    [InlineData("games", """[null]""")]
    [InlineData("games", """[{"appId":0,"name":"A","minutes":1}]""")]
    [InlineData("games", """[{"appId":1,"name":"A","minutes":-1}]""")]
    [InlineData("games", """[{"appId":1,"name":"A","minutes":99999999999}]""")]
    [InlineData("import", """{"added":-1,"skipped":0}""")]
    [InlineData("pcs", """[{"id":1,"name":null,"platform":"linux"}]""")]
    [InlineData("pcs", """[null]""")]
    public async Task A_malformed_answer_is_a_failure_of_the_site(string what, string body)
    {
        var handler = new FakeHandler(_ => FakeHandler.Json(body));

        var failure = await Assert.ThrowsAsync<ApiException>(() => Call(Api(handler), what));

        Assert.Equal(ApiFailure.Server, failure.Kind);
    }

    [Theory]
    [InlineData("catalog")]
    [InlineData("pcs")]
    [InlineData("games")]
    public async Task A_huge_list_is_refused(string what)
    {
        var handler = new FakeHandler(_ => FakeHandler.Json(Many(10_001, i => what switch
        {
            "catalog" => $$"""{"id":{{i}},"title":"A","genres":[]}""",
            "pcs" => $$"""{"id":{{i}},"name":"A","platform":"linux"}""",
            _ => $$"""{"appId":{{i}},"name":"A","minutes":0,"isInLibrary":false}""",
        })));

        await Assert.ThrowsAsync<ApiException>(() => Call(Api(handler), what));
    }

    [Theory]
    [InlineData("add")]
    [InlineData("import")]
    [InlineData("contact")]
    public async Task A_post_that_may_have_arrived_is_sent_only_once(string what)
    {
        var handler = new FakeHandler(_ => FakeHandler.Error(503, "contact_unconfirmed"));
        var api = Api(handler);

        await Assert.ThrowsAsync<ApiException>(() => what == "contact"
            ? api.SendContactAsync(new ContactMessage(ContactSubject.Bug, null, null, "0123456789", false), Token)
            : Call(api, what));

        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task A_bug_report_names_no_game_and_no_save()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json("{}"));

        await Api(handler).SendContactAsync(new ContactMessage(ContactSubject.Suggestion, null, null, "0123456789", false), Token);

        var body = System.Text.Json.JsonDocument.Parse(Assert.Single(handler.Requests).Body).RootElement;
        Assert.Equal("suggestion", body.GetProperty("subject").GetString());
        Assert.Equal(System.Text.Json.JsonValueKind.Null, body.GetProperty("gameId").ValueKind);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, body.GetProperty("saveId").ValueKind);
        Assert.False(body.GetProperty("includeSave").GetBoolean());
    }
}
