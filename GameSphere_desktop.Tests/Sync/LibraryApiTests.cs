using System.Text.Json;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>The reads of the account, with answers written as the server writes them.</summary>
public sealed class LibraryApiTests
{
    private const string Cover = "/library/7/cover/0f8fad5bd9cb469fa165708677289501";
    private static readonly string Pc = """{"id":1,"name":"Sala","account":""";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GameSphereApi Api(FakeHandler handler) =>
        new(handler, ServerAddress.Default, () => "gsd_a", new ManualClock());

    private static GameSphereApi Answering(string json) => Api(new FakeHandler(_ => FakeHandler.Json(json)));

    private static object Entry(int id, string title = "Celeste", string description = "About it.", string review = "Good.",
        string status = "playing", string? coverUrl = Cover) => new
    {
        id, title, description, genres = new[] { "platformer" }, releaseDate = "2018-01-25", cardColor = "sea", status, catalogId = 3,
        coverUrl, createdAt = "2026-12-01T00:00:00Z", updatedAt = "2026-12-01T00:00:00Z",
        playTime = new { minutes = 60, selectedSource = "pc", sources = new[] { new { source = "pc", minutes = 60, recordedAt = "2026-12-01T00:00:00Z" } } },
        length = new { storyMinutes = 480, normalMinutes = (int?)null, completeMinutes = 900, isEndless = false, addOns = new[] { new { name = "Farewell", minutes = 120 } } },
        hasOwnCover = true, review = new { score = 9, text = review, reviewedAt = "2026-12-01T00:00:00Z" },
        progress = new { completed = 1, total = 2, lastSaveAt = (string?)null },
    };

    private static string Page(params object[] items) =>
        JsonSerializer.Serialize(new { items, total = items.Length, page = 1, pageSize = 48 }, JsonSerializerOptions.Web);

    [Fact]
    public async Task A_page_of_the_library_is_read_with_the_key()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json(Page(Entry(7))));

        var game = Assert.Single((await Api(handler).LibraryPageAsync(2, Token)).Items);

        var sent = Assert.Single(handler.Requests);
        Assert.Equal(("/api/library?sort=title&page=2&pageSize=48", "Device gsd_a"), (sent.Uri.PathAndQuery, sent.Authorization));
        Assert.Equal(
            (7, "Celeste", SiteGameStatus.Playing, SiteCardColor.Sea, (int?)60, 9, 1, Cover),
            (game.Id, game.Title, game.Status, game.CardColor, game.PlayTime.Minutes, game.Review!.Score, game.Progress!.Completed, game.CoverUrl));
        Assert.Equal(SitePlayTimeSource.Pc, game.PlayTime.SelectedSource);
        Assert.Equal("Farewell", Assert.Single(game.Length!.AddOns).Name);
    }

    [Fact]
    public async Task A_full_page_of_long_texts_is_not_too_large()
    {
        // Each of these letters is six bytes in the JSON the server writes.
        var text = new string('ç', 4000);
        var page = Page([.. Enumerable.Range(1, 48).Select(id => Entry(id, description: text, review: text))]);
        Assert.True(page.Length > 2 * 1024 * 1024);

        var read = await Answering(page).LibraryPageAsync(1, Token);

        Assert.Equal(48, read.Items.Count);
        Assert.Equal(text, read.Items[0].Description);
    }

    [Fact]
    public async Task Texts_are_made_safe_to_show_and_addresses_that_are_not_safe_are_left_out()
    {
        var page = Page(Entry(1, "A\u202e\u0007B", "line one\nline\u0000 two", coverUrl: "file:///etc/passwd"));

        var game = Assert.Single((await Answering(page).LibraryPageAsync(1, Token)).Items);

        Assert.Equal(("AB", "line one\nline two", null), (game.Title, game.Description, game.CoverUrl));
    }

    [Fact]
    public async Task A_name_that_shows_nothing_does_not_hide_the_other_games_and_saves()
    {
        var page = Page(Entry(1, "\u202e"), Entry(2, "Hades"));
        const string saves = """
            [{"id":4,"version":1,"fileName":"\u202e","sizeBytes":10,"uploadedAt":"2026-12-01T00:00:00Z","reader":null,"metrics":{}},
            {"id":5,"version":2,"fileName":"slot.sav","sizeBytes":10,"uploadedAt":"2026-12-01T00:00:00Z","reader":null,"metrics":{}}]
            """;

        var games = (await Answering(page).LibraryPageAsync(1, Token)).Items;
        var kept = await Answering(saves).SavesAsync(7, Token);

        Assert.Equal(["?", "Hades"], games.Select(game => game.Title));
        Assert.Equal(["?", "slot.sav"], kept.Select(save => save.FileName));
    }

    [Theory]
    [InlineData("""{"items":null,"total":0,"page":1,"pageSize":48}""")]
    [InlineData("""{"items":[null],"total":1,"page":1,"pageSize":48}""")]
    [InlineData("""{"items":[],"total":-1,"page":1,"pageSize":48}""")]
    [InlineData("""{"items":[{"id":1,"title":"A"}],"total":1,"page":1,"pageSize":48}""")]
    [InlineData("not json")]
    public async Task A_page_that_cannot_be_used_is_a_failure_of_the_server(string answer)
    {
        var failure = await Assert.ThrowsAsync<ApiException>(() => Answering(answer).LibraryPageAsync(1, Token));

        Assert.Equal(ApiFailure.Server, failure.Kind);
    }

    [Fact]
    public async Task An_unknown_status_or_too_many_games_are_refused()
    {
        foreach (var page in new[] { Page(Entry(1, status: "lost")), Page([.. Enumerable.Range(1, 49).Select(id => Entry(id))]) })
        {
            await Assert.ThrowsAsync<ApiException>(() => Answering(page).LibraryPageAsync(1, Token));
        }
    }

    [Fact]
    public async Task The_page_of_a_game_and_the_account_reads()
    {
        var handler = new FakeHandler(request => FakeHandler.Json(request.Path switch
        {
            "/api/library/7" => JsonSerializer.Serialize(Entry(7), JsonSerializerOptions.Web),
            "/api/library/7/achievements" => """
                {"total":1,"completed":0,"items":[{"id":1,"metric":"hours","tier":1,"target":10,"difficulty":"godGamer","xp":5,
                "progress":2,"state":"inProgress","earnedAt":null,"steam":{"name":null,"description":null,"iconUrl":null,"percent":1.5,"isHidden":true}}]}
                """,
            "/api/library/7/saves" => """[{"id":4,"version":1,"fileName":"slot.sav","sizeBytes":10,"uploadedAt":"2026-12-01T00:00:00Z","reader":"witcher","metrics":{}}]""",
            "/api/library/achievements/general" => """[{"id":"games","value":3,"tier":1,"earnedXp":10,"totalXp":40,"goals":[{"target":1,"tier":1,"xp":10}]}]""",
            "/api/library/medals" => """[{"id":"collector","group":"library","value":3,"tier":0,"goals":[5,10]}]""",
            _ => """{"xp":100,"level":2,"xpInLevel":10,"xpForNextLevel":50,"completed":1}""",
        }));
        var api = Api(handler);

        Assert.Equal(7, (await api.GameAsync(7, Token)).Id);
        var achievement = Assert.Single((await api.AchievementsAsync(7, Token)).Items);
        Assert.Equal((AchievementDifficulty.GodGamer, AchievementState.InProgress, true), (achievement.Difficulty, achievement.State, achievement.Steam!.IsHidden));
        var save = Assert.Single(await api.SavesAsync(7, Token));
        Assert.Equal((4, "witcher"), (save.Id, save.Reader));
        Assert.Equal(1, Assert.Single(Assert.Single(await api.GeneralAchievementsAsync(Token)).Goals).Tier);
        Assert.Equal("library", Assert.Single(await api.MedalsAsync(Token)).Group);
        Assert.Equal(2, (await api.ProgressAsync(Token)).Level);
        Assert.All(handler.Requests, request => Assert.Equal((HttpMethod.Get, "Device gsd_a"), (request.Method, request.Authorization)));
    }

    [Fact]
    public async Task A_cover_of_the_person_is_read_only_from_its_address()
    {
        var handler = new FakeHandler(_ => FakeHandler.Json("image"));

        Assert.NotEmpty(await Api(handler).OwnCoverAsync(Cover, Token));
        Assert.Equal("/api" + Cover, Assert.Single(handler.Requests).Path);
        foreach (var other in new[] { "https://elsewhere.test/a.png", "/library/7/cover/../../devices", "/devices/current" })
        {
            await Assert.ThrowsAsync<ArgumentException>(() => Api(handler).OwnCoverAsync(other, Token));
        }

        Assert.Single(handler.Requests);
    }

    [Theory]
    [InlineData("""{"firstName":"Rita","lastName":"T"}}""", "Rita")]
    [InlineData("""{"firstName":"","lastName":"T"}}""", null)]
    [InlineData("null}", null)]
    public async Task The_account_comes_with_the_check_and_a_bad_one_does_not_break_the_link(string account, string? name)
    {
        var pc = await Answering(Pc + account).CheckAsync(Token);

        Assert.Equal((1, name), (pc.Id, pc.Account?.FirstName));
    }
}
