using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Tracking;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.Stores;

/// <summary>The acceptance criteria of the plan of the Epic hours that are of the app. Epic and the site are false.</summary>
[Collection(nameof(TestDesk))]
public sealed class StoreHoursSyncTests
{
    private const string Rocket = "Rocket League";
    private const string Witcher = "Witcher";

    private static FoundGame Game(string title, HeroicRunner runner, string app) =>
        new(title, GameStore.Heroic, $"/pc/home/games/{title}", null, null, false) { Heroic = new HeroicGame(runner, app) };

    private static void Answer(TestDesk desk, params (string App, int Minutes)[] games) => desk.EpicAnswer = () => FakeHandler.Json(
        "[" + string.Join(',', games.Select(game => $$"""{"artifactId":"{{game.App}}","totalTime":{{game.Minutes * 60}}}""")) + "]");

    /// <summary>A linked PC with Rocket League of Epic and a game of GOG, installed by Heroic, both in the library.</summary>
    private static async Task<TestDesk> DeskAsync(string? heroicVersion = "2.22.4", TemporaryData? data = null)
    {
        var desk = new TestDesk(data).With(Game(Rocket, HeroicRunner.Legendary, "Sugar"), Game(Witcher, HeroicRunner.Gog, "1207"));
        desk.Heroic.SignIn(desk.Clock.GetUtcNow().AddDays(30));
        desk.Heroic.Played(FakeHeroic.Native, ("Sugar", 100), ("1207", 45));
        if (heroicVersion is not null)
        {
            desk.Heroic.Version(heroicVersion);
        }

        Answer(desk, ("Sugar", 600));
        await desk.ImportAsync();
        await IdleAsync(desk);
        return desk;
    }

    private static Task IdleAsync(TestDesk desk) => TestDesk.Until(() => !desk.Session.Stores.IsReading && !desk.Session.IsSending);

    private static async Task NextAsync(TestDesk desk)
    {
        desk.Clock.Advance(TimeSpan.FromMinutes(11));
        await IdleAsync(desk);
        await desk.Session.Stores.UpdateAsync();
        await IdleAsync(desk);
    }

    private static int Id(TestDesk desk, string title) => desk.Kept(title).GameId!.Value;

    private static async Task LinkAsync(TestDesk desk)
    {
        Assert.Equal(EpicLinkResult.Linked, await desk.Session.Stores.LinkEpicAsync());
        await IdleAsync(desk);
    }

    [AvaloniaFact]
    public async Task Without_confirming_the_session_is_not_read_and_epic_is_not_asked()
    {
        using var desk = new TestDesk().With(Game(Rocket, HeroicRunner.Legendary, "Sugar"));
        // Reading it would leave a line in the log.
        desk.Heroic.Write(FakeHeroic.Native + "legendaryConfig/legendary/user.json", "{");
        desk.Heroic.Played(FakeHeroic.Native, ("Sugar", 100));
        await desk.ImportAsync();
        await NextAsync(desk);

        Assert.Empty(desk.EpicHandler.Requests);
        Assert.DoesNotContain(desk.Log.Entries, entry => entry.Where.StartsWith("Heroic", StringComparison.Ordinal));
        Assert.True(desk.Session.Stores.HasSession);
        Assert.Equal([$"put {Id(desk, Rocket)} heroic 100"], desk.Server.Hours.Sends);
    }

    [AvaloniaFact]
    public async Task Linked_sends_the_epic_total_with_the_time_of_heroic_and_the_gog_time()
    {
        using var desk = await DeskAsync();

        await LinkAsync(desk);

        Assert.Equal(700, desk.Server.Hours.Hours[(Id(desk, Rocket), "epic")]);
        Assert.Equal(45, desk.Server.Hours.Hours[(Id(desk, Witcher), "heroic")]);
        Assert.Equal((600, 100), desk.Session.Stores.PartsOf(Id(desk, Rocket)));
        Assert.NotNull(desk.Session.Stores.State.EpicReadAt);
        Assert.Empty(desk.Session.Stores.CaughtUp);
    }

    [AvaloniaTheory]
    [InlineData("3.0.0")]
    [InlineData(null)]
    public async Task A_heroic_that_may_already_send_its_time_is_not_added(string? version)
    {
        using var desk = await DeskAsync(version);

        await LinkAsync(desk);

        Assert.Equal(600, desk.Server.Hours.Hours[(Id(desk, Rocket), "epic")]);
    }

    [AvaloniaFact]
    public async Task The_same_total_is_sent_once_while_the_app_runs_and_all_again_after_it_opens()
    {
        using var data = new TemporaryData();
        string[] sent;
        using (var desk = await DeskAsync(data: data))
        {
            await LinkAsync(desk);
            var sends = desk.Server.Hours.Sends.Count;
            await NextAsync(desk);
            Assert.Equal(sends, desk.Server.Hours.Sends.Count);
            // Without the sends of before Epic was linked, which were of the same games.
            sent = [.. desk.Server.Hours.Sends.Where(what => !what.Contains($"{Id(desk, Rocket)} heroic")).Order()];
        }

        using var again = new TestDesk(data);
        again.Heroic.SignIn(again.Clock.GetUtcNow().AddDays(30));
        again.Heroic.Played(FakeHeroic.Native, ("Sugar", 100), ("1207", 45));
        again.Heroic.Version("2.22.4");
        Answer(again, ("Sugar", 600));
        await again.StartAsync();
        await NextAsync(again);

        // The site can have lost a total meanwhile, and sending it again changes nothing there.
        Assert.Equal(sent, again.Server.Hours.Sends.Order());
        Assert.Empty(again.Session.Stores.CaughtUp);
        await NextAsync(again);
        Assert.Equal(sent.Length, again.Server.Hours.Sends.Count);
    }

    [AvaloniaFact]
    public async Task A_later_reading_that_raises_the_hours_says_how_much_was_played_without_the_app()
    {
        using var desk = await DeskAsync();
        await TestDesk.Until(() => desk.Session.Library.Library is not null && !desk.Session.Library.IsReading);
        var id = Id(desk, Rocket);
        desk.Server.Site.Games.Clear();
        desk.Server.Site.Games.Add(FakeSite.Game(id, Rocket) with { PlayTime = new SiteGameHours(700, SitePlayTimeSource.Pc, []) });
        await desk.Session.Library.RefreshAsync();
        await LinkAsync(desk);

        Answer(desk, ("Sugar", 702));
        await NextAsync(desk);

        Assert.Equal(102, desk.Session.Stores.CaughtUp[id]);
    }

    [AvaloniaFact]
    public async Task What_was_played_without_the_app_is_counted_from_what_the_site_said_and_not_from_what_waits()
    {
        using var desk = await DeskAsync();
        await TestDesk.Until(() => desk.Session.Library.Library is not null && !desk.Session.Library.IsReading);
        var id = Id(desk, Rocket);
        desk.Server.Site.Games.Clear();
        desk.Server.Site.Games.Add(FakeSite.Game(id, Rocket) with { PlayTime = new SiteGameHours(700, SitePlayTimeSource.Pc, []) });
        await desk.Session.Library.RefreshAsync();
        await LinkAsync(desk);
        desk.Outbox.QueueChange(PendingChange.Hours(id, Rocket, 5000, desk.Clock.GetUtcNow()));

        Answer(desk, ("Sugar", 702));
        await NextAsync(desk);

        Assert.Equal(102, desk.Session.Stores.CaughtUp[id]);
    }

    [AvaloniaTheory]
    [InlineData(500, null, 5)]
    [InlineData(429, 420, 7)]
    public async Task A_total_that_the_site_failed_goes_again_at_the_normal_pace(int status, int? asked, int minutes)
    {
        using var desk = await DeskAsync();
        var isFailing = true;
        desk.Server.Hours.Before = what => isFailing && what.StartsWith("put ", StringComparison.Ordinal)
            ? Task.FromException(new ApiException(
                status == 429 ? ApiFailure.Limited : ApiFailure.Server, status: status,
                retryAfter: asked is { } seconds ? TimeSpan.FromSeconds(seconds) : null))
            : Task.CompletedTask;
        Answer(desk, ("Sugar", 702));
        desk.Clock.Advance(TimeSpan.FromMinutes(11));
        await desk.Session.Stores.UpdateAsync();
        await IdleAsync(desk);
        var sent = desk.Server.Hours.Sends.Count;
        isFailing = false;

        desk.Clock.Advance(TimeSpan.FromMinutes(minutes) - TimeSpan.FromSeconds(1));
        await IdleAsync(desk);
        Assert.Equal(sent, desk.Server.Hours.Sends.Count);
        desk.Clock.Advance(TimeSpan.FromSeconds(1));

        await TestDesk.Until(() => desk.Server.Hours.Sends.Count > sent);
    }

    [AvaloniaTheory]
    [InlineData(401, EpicFailure.SessionExpired)]
    [InlineData(500, EpicFailure.Unavailable)]
    public async Task When_epic_fails_its_games_send_nothing_and_the_last_hours_stay(int status, EpicFailure failure)
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        var (sends, readAt) = (desk.Server.Hours.Sends.Count, desk.Session.Stores.State.EpicReadAt);

        desk.Heroic.Played(FakeHeroic.Native, ("Sugar", 500), ("1207", 50));
        desk.EpicAnswer = () => FakeHandler.Error(status);
        await NextAsync(desk);

        Assert.Equal([$"put {Id(desk, Witcher)} heroic 50"], desk.Server.Hours.Sends.Skip(sends));
        Assert.Equal((failure, readAt), (desk.Session.Stores.State.EpicFailure, desk.Session.Stores.State.EpicReadAt));
        Assert.Null(desk.Session.Problem);
    }

    [AvaloniaFact]
    public async Task An_expired_session_of_heroic_asks_for_heroic_and_does_not_contact_epic()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        var asked = desk.EpicHandler.Requests.Count;

        desk.Heroic.SignIn(desk.Clock.GetUtcNow());
        await NextAsync(desk);

        Assert.Equal(EpicFailure.SessionExpired, desk.Session.Stores.State.EpicFailure);
        Assert.Equal(asked, desk.EpicHandler.Requests.Count);
    }

    [AvaloniaTheory]
    [InlineData(ApiFailure.Offline, "", SteamReading.Offline)]
    [InlineData(ApiFailure.Rejected, "steam_not_linked", SteamReading.NotLinked)]
    [InlineData(ApiFailure.Rejected, "steam_private", SteamReading.Private)]
    [InlineData(ApiFailure.Rejected, "steam_unavailable", SteamReading.Unavailable)]
    public async Task What_happens_to_steam_does_not_stop_the_other_stores(ApiFailure kind, string code, SteamReading reading)
    {
        using var desk = await DeskAsync();
        desk.Server.Hours.Before = what => what == "steam" ? Task.FromException(new ApiException(kind, code)) : Task.CompletedTask;

        await LinkAsync(desk);

        Assert.Equal(reading, desk.Session.Stores.State.Steam);
        Assert.Equal(700, desk.Server.Hours.Hours[(Id(desk, Rocket), "epic")]);
        Assert.Null(desk.Session.Problem);
    }

    [AvaloniaFact]
    public async Task Without_a_connection_the_hours_of_epic_keep_their_date_also_with_nothing_to_send()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        var readAt = desk.Session.Stores.State.EpicReadAt;
        desk.Server.Hours.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));

        await NextAsync(desk);

        Assert.Equal((EpicFailure.Offline, readAt), (desk.Session.Stores.State.EpicFailure, desk.Session.Stores.State.EpicReadAt));
    }

    [AvaloniaFact]
    public async Task Readings_are_at_least_10_minutes_apart_and_a_request_in_between_runs_after()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        var reads = desk.Server.Hours.Asked.Count(what => what == "steam");

        Assert.False(await desk.Session.Stores.UpdateAsync());
        desk.Clock.Advance(TimeSpan.FromMinutes(9));
        Assert.Equal(reads, desk.Server.Hours.Asked.Count(what => what == "steam"));
        desk.Clock.Advance(TimeSpan.FromMinutes(1));

        await TestDesk.Until(() => desk.Server.Hours.Asked.Count(what => what == "steam") == reads + 1);
        await IdleAsync(desk);
    }

    [AvaloniaFact]
    public async Task Closing_a_game_asks_for_a_reading()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        desk.Clock.Advance(TimeSpan.FromMinutes(11));
        await IdleAsync(desk);
        var reads = desk.Server.Hours.Asked.Count(what => what == "steam");

        desk.Programs.Running = [new RunningProgram(1, $"/pc/home/games/{Rocket}/game.exe", ["game.exe"])];
        await desk.Session.Background.TickAsync();
        desk.Programs.Running = [];
        for (var i = 0; i < 3; i++)
        {
            desk.Clock.Advance(TimeSpan.FromSeconds(20));
            await desk.Session.Background.TickAsync();
        }

        await TestDesk.Until(() => desk.Server.Hours.Asked.Count(what => what == "steam") > reads);
        await IdleAsync(desk);
    }

    [AvaloniaFact]
    public async Task The_session_of_epic_is_nowhere_but_in_the_request_to_epic()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        desk.EpicAnswer = () => throw new HttpRequestException($"Refused {FakeHeroic.Account}");
        await NextAsync(desk);

        Assert.All(desk.EpicHandler.Requests, request => Assert.Equal("library-service.live.use1a.on.epicgames.com", request.Uri.Host));
        Assert.Empty(desk.Data.FilesWith(FakeHeroic.Token));
        Assert.Empty(desk.Data.FilesWith(FakeHeroic.Account));
        Assert.DoesNotContain(desk.Log.Entries, entry => entry.Error.ToString().Contains(FakeHeroic.Token)
            || entry.Error.ToString().Contains(FakeHeroic.Account));
        Assert.DoesNotContain(desk.Library.Handler.Requests, request =>
            $"{request.Uri} {request.Body} {request.Authorization}".Contains(FakeHeroic.Token));
        Assert.DoesNotContain(desk.Server.Hours.Asked, what => what.Contains(FakeHeroic.Token));
    }

    [AvaloniaFact]
    public async Task Unlinking_epic_removes_its_hours_on_the_site_first()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        desk.Server.Hours.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));

        Assert.Equal(ApiFailure.Offline, await desk.Session.Stores.UnlinkEpicAsync());
        Assert.True(desk.Session.Stores.State.IsEpicLinked);

        desk.Server.Hours.Before = _ => Task.CompletedTask;
        Assert.Null(await desk.Session.Stores.UnlinkEpicAsync());

        Assert.False(desk.Session.Stores.State.IsEpicLinked);
        Assert.Empty(desk.Session.Stores.State.Sent);
        Assert.Contains("delete epic", desk.Server.Hours.Asked);
    }

    [AvaloniaFact]
    public async Task After_unlinking_epic_its_games_are_sent_at_once_with_the_time_of_heroic_and_the_others_again()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        var sends = desk.Server.Hours.Sends.Count;

        Assert.Null(await desk.Session.Stores.UnlinkEpicAsync());

        // At once, without waiting for the time of the next reading.
        await TestDesk.Until(() => desk.Server.Hours.Sends.Count >= sends + 2 && !desk.Session.Stores.IsReading);
        Assert.Equal(
            new[] { $"put {Id(desk, Rocket)} heroic 100", $"put {Id(desk, Witcher)} heroic 45" }.Order(),
            desk.Server.Hours.Sends.Skip(sends).Order());
    }

    [AvaloniaFact]
    public async Task A_game_that_the_site_no_longer_has_is_not_sent_again()
    {
        using var desk = await DeskAsync();
        desk.Server.Hours.Before = what => what.Contains(" epic ")
            ? Task.FromException(new ApiException(ApiFailure.Rejected, "game_not_found", status: 404))
            : Task.CompletedTask;
        await LinkAsync(desk);
        var sends = desk.Server.Hours.Sends.Count;

        Answer(desk, ("Sugar", 900));
        await NextAsync(desk);

        Assert.Equal(sends, desk.Server.Hours.Sends.Count);
    }

    [AvaloniaFact]
    public async Task A_key_that_the_site_refuses_ends_the_link_and_everything_about_the_stores()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        desk.Server.Hours.Before = _ => Task.FromException(new ApiException(ApiFailure.Unauthorized));
        desk.Clock.Advance(TimeSpan.FromMinutes(11));

        await desk.Session.Stores.UpdateAsync();

        await TestDesk.Until(() => !desk.Session.IsLinked && desk.Server.ForgottenKeys == 1);
        Assert.Equal(StoreState.None, desk.Session.Stores.State);
    }

    [AvaloniaFact]
    public async Task Unlinking_the_pc_forgets_the_stores()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);

        Assert.Null(await desk.Session.UnlinkAsync());

        Assert.Equal(StoreState.None, desk.Session.Stores.State);
        await TestDesk.Until(() => new LocalState(desk.Data.Folder, desk.Log).Stores == StoreState.None);
    }

    [AvaloniaFact]
    public async Task The_list_has_the_named_games_with_hours_the_longest_first()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        desk.Heroic.Library(
            ("Sugar", Rocket, false), ("alan", "Alan Wake", false), ("gris", "GRIS", false), ("extra", "Extra", true), ("zero", "Zero", false));
        Answer(desk, ("gris", 240), ("Sugar", 600), ("alan", 1450), ("extra", 50), ("zero", 0), ("unknown", 70), ("other", 0));

        var offers = await desk.Session.Stores.OffersAsync();

        Assert.Equal(
            [("Alan Wake", 1450, false), (Rocket, 700, true), ("GRIS", 240, false)],
            offers.Games.Select(offer => (offer.Title, offer.Minutes, offer.IsInLibrary)));
        Assert.Equal(1, offers.Nameless);
    }

    [AvaloniaFact]
    public async Task Bringing_games_adds_them_without_hours_and_then_sends_the_epic_total()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        var hours = desk.Server.Hours;
        hours.Library["Owned"] = 9;
        hours.Matches["Alan Wake"] = new MatchedGame(null, FakeLibrary.Entry(1, "Alan Wake"), []);
        hours.Matches["Prey"] = new MatchedGame(null, null, [FakeLibrary.Entry(2, "Prey", 2006), FakeLibrary.Entry(3, "Prey", 2017)]);
        hours.Matches["Kept"] = new MatchedGame(9, null, []);

        var result = await desk.Session.Stores.BringAsync(
            [new EpicPick("alan", "Alan Wake", 1450), new EpicPick("prey", "Prey", 100), new EpicPick("kept", "Kept", 30),
                new EpicPick("owned", "Owned", 20)]);

        Assert.Equal((1, null), (result.Added, result.Failure));
        Assert.Equal("prey", Assert.Single(result.Doubts).AppName);
        Assert.All(hours.Imported, game => Assert.Null(game.Minutes));
        Assert.Equal(["Alan Wake", "Owned"], hours.Imported.Select(game => game.Title));
        var alan = hours.Library["Alan Wake"];
        Assert.Equal(1450, hours.Hours[(alan, "epic")]);
        Assert.DoesNotContain(hours.Hours.Keys, key => key.Game == 9);
        Assert.Equal(new BroughtGame("alan", "Alan Wake", alan), Assert.Single(desk.Session.Stores.State.Brought));

        // It is not installed, and its hours still go up.
        Answer(desk, ("Sugar", 600), ("alan", 1500));
        await NextAsync(desk);
        Assert.Equal(1500, hours.Hours[(alan, "epic")]);

        var chosen = await desk.Session.Stores.BringAsync([new EpicPick("prey", "Prey", 100, IsDecided: true, CatalogId: 3)]);
        Assert.Equal(1, chosen.Added);
        Assert.Equal(3, hours.Imported[^1].CatalogId);
    }

    [AvaloniaFact]
    public async Task A_site_that_does_not_answer_adds_nothing()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        desk.Server.Hours.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));

        var result = await desk.Session.Stores.BringAsync([new EpicPick("alan", "Alan Wake", 1450)]);

        Assert.Equal((0, ApiFailure.Offline), (result.Added, result.Failure));
        Assert.Empty(desk.Session.Stores.State.Brought);
    }
}
