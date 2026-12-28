using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;

namespace GameSphere_desktop.Tests.Stores;

/// <summary>Cases taken from the plan of the Epic hours: timing, unlinking and changes of account.</summary>
[Collection(nameof(TestDesk))]
public sealed class StoreHoursIndependentTests
{
    private const string Rocket = "Rocket League";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static FoundGame Game(string title, string app) =>
        new(title, GameStore.Heroic, $"/pc/home/games/{title}", null, null, false)
        {
            Heroic = new HeroicGame(HeroicRunner.Legendary, app),
        };

    private static void Answer(TestDesk desk, params (string App, int Minutes)[] games) => desk.EpicAnswer = () => FakeHandler.Json(
        "[" + string.Join(',', games.Select(game => $$"""{"artifactId":"{{game.App}}","totalTime":{{game.Minutes * 60}}}""")) + "]");

    private static Task IdleAsync(TestDesk desk) => TestDesk.Until(() => !desk.Session.Stores.IsReading && !desk.Session.IsSending);

    private static async Task<TestDesk> DeskAsync(TemporaryData? data = null)
    {
        var desk = new TestDesk(data).With(Game(Rocket, "Sugar"));
        desk.Heroic.SignIn(desk.Clock.GetUtcNow().AddDays(30));
        desk.Heroic.Played(FakeHeroic.Native, ("Sugar", 100));
        desk.Heroic.Version("2.22.4");
        Answer(desk, ("Sugar", 600));
        await desk.ImportAsync();
        await IdleAsync(desk);
        return desk;
    }

    private static async Task LinkAsync(TestDesk desk)
    {
        Assert.Equal(EpicLinkResult.Linked, await desk.Session.Stores.LinkEpicAsync());
        await IdleAsync(desk);
    }

    private static int Reads(TestDesk desk) => desk.Server.Hours.Asked.Count(what => what == "steam");

    [AvaloniaFact]
    public async Task Unlinking_the_pc_while_epic_is_read_cancels_the_link_without_an_error()
    {
        using var desk = await DeskAsync();
        using var asked = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        desk.EpicAnswer = () =>
        {
            asked.Set();
            release.Wait(TimeSpan.FromSeconds(10), Token);
            // What a real connection does when it is cancelled.
            throw new TaskCanceledException();
        };
        var linking = desk.Session.Stores.LinkEpicAsync();
        await TestDesk.Until(() => asked.IsSet);

        Assert.Null(await desk.Session.UnlinkAsync());
        release.Set();

        Assert.Equal(EpicLinkResult.Cancelled, await linking);
        Assert.Equal(StoreState.None, desk.Session.Stores.State);
    }

    [AvaloniaFact]
    public async Task An_answer_that_arrives_after_the_pc_was_unlinked_leaves_nothing_of_that_account()
    {
        using var desk = await DeskAsync();
        var held = new TaskCompletionSource();
        desk.Server.Hours.Before = what => what.Contains(" epic ") ? held.Task : Task.CompletedTask;
        var linking = desk.Session.Stores.LinkEpicAsync();
        await TestDesk.Until(() => desk.Server.Hours.Sends.Any(what => what.Contains(" epic ")));

        Assert.Null(await desk.Session.UnlinkAsync());
        held.SetException(new ApiException(ApiFailure.Rejected, "game_not_found", status: 404));
        await linking;
        await IdleAsync(desk);

        // The number of a game of the other account would stop the hours of a game of the next one.
        Assert.Empty(desk.Session.Stores.State.Missing);
        Assert.Equal(StoreState.None, desk.Session.Stores.State);
    }

    [AvaloniaFact]
    public async Task A_run_in_the_middle_of_unlinking_the_pc_sends_nothing_more_and_keeps_nothing()
    {
        using var desk = await DeskAsync();
        var held = new TaskCompletionSource();
        desk.Server.Hours.Before = what => what == "steam" ? held.Task : Task.CompletedTask;
        var linking = desk.Session.Stores.LinkEpicAsync();
        await TestDesk.Until(() => desk.Session.Stores.IsReading && Reads(desk) > 1);
        var sends = desk.Server.Hours.Sends.Count;

        Assert.Null(await desk.Session.UnlinkAsync());
        held.SetResult();

        Assert.Equal(EpicLinkResult.Cancelled, await linking);
        await IdleAsync(desk);
        Assert.Equal(sends, desk.Server.Hours.Sends.Count);
        Assert.Equal(StoreState.None, desk.Session.Stores.State);
    }

    [AvaloniaFact]
    public async Task Unlinking_epic_in_the_middle_of_a_run_leaves_no_epic_hours()
    {
        using var desk = await DeskAsync();
        var held = new TaskCompletionSource();
        desk.Server.Hours.Before = what => what.Contains(" epic ") ? held.Task : Task.CompletedTask;
        var linking = desk.Session.Stores.LinkEpicAsync();
        await TestDesk.Until(() => desk.Server.Hours.Sends.Any(what => what.Contains(" epic ")));

        var cutting = desk.Session.Stores.UnlinkEpicAsync();
        held.SetResult();
        await linking;
        Assert.Null(await cutting);
        await IdleAsync(desk);

        Assert.DoesNotContain(desk.Server.Hours.Hours.Keys, key => key.Store == "epic");
        Assert.DoesNotContain(desk.Session.Stores.State.Sent, sent => sent.Store == "epic");
        Assert.False(desk.Session.Stores.State.IsEpicLinked);
    }

    [AvaloniaFact]
    public async Task Games_added_while_epic_is_being_unlinked_get_no_epic_hours()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        var held = new TaskCompletionSource();
        desk.Server.Hours.Before = what => what == "delete epic" ? held.Task : Task.CompletedTask;
        var cutting = desk.Session.Stores.UnlinkEpicAsync();
        await TestDesk.Until(() => desk.Server.Hours.Asked.Contains("delete epic"));

        var bringing = desk.Session.Stores.BringAsync([new EpicPick("alan", "Alan Wake", 1450)]);
        held.SetResult();
        Assert.Null(await cutting);
        await bringing;

        Assert.DoesNotContain(desk.Server.Hours.Hours.Keys, key => key.Store == "epic");
    }

    [AvaloniaFact]
    public async Task After_unlinking_epic_neither_the_session_nor_epic_is_touched_again()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        Assert.Null(await desk.Session.Stores.UnlinkEpicAsync());
        var asked = desk.EpicHandler.Requests.Count;
        // Reading it would leave a line in the log.
        desk.Heroic.Write(FakeHeroic.Native + "legendaryConfig/legendary/user.json", "{");

        desk.Clock.Advance(TimeSpan.FromMinutes(11));
        await IdleAsync(desk);
        await desk.Session.Stores.UpdateAsync();
        await IdleAsync(desk);

        Assert.Equal(asked, desk.EpicHandler.Requests.Count);
        Assert.DoesNotContain(desk.Log.Entries, entry => entry.Where.StartsWith("Heroic.Session", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task A_pc_that_is_not_linked_reads_no_session_and_asks_nobody()
    {
        using var desk = new TestDesk(isLinked: false);
        desk.Heroic.Write(FakeHeroic.Native + "legendaryConfig/legendary/user.json", "{");
        await desk.Main.StartAsync();

        Assert.Equal(EpicLinkResult.Cancelled, await desk.Session.Stores.LinkEpicAsync());
        await desk.Session.Stores.UpdateAsync();
        await desk.Session.Stores.OffersAsync();
        await desk.Session.Stores.BringAsync([]);

        Assert.Empty(desk.EpicHandler.Requests);
        Assert.Empty(desk.Server.Hours.Asked);
        Assert.DoesNotContain(desk.Log.Entries, entry => entry.Where.StartsWith("Heroic", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task A_clock_that_was_put_back_does_not_block_the_reading()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        var reads = Reads(desk);

        desk.Clock.Advance(TimeSpan.FromDays(-1));
        await IdleAsync(desk);
        Assert.True(await desk.Session.Stores.UpdateAsync());

        Assert.Equal(reads + 1, Reads(desk));
    }

    [AvaloniaFact]
    public async Task A_request_during_a_reading_runs_when_10_minutes_passed()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        desk.Clock.Advance(TimeSpan.FromMinutes(11));
        await IdleAsync(desk);
        var held = new TaskCompletionSource();
        desk.Server.Hours.Before = what => what == "steam" ? held.Task : Task.CompletedTask;
        var reads = Reads(desk);
        var first = desk.Session.Stores.UpdateAsync();
        await TestDesk.Until(() => Reads(desk) == reads + 1);

        desk.Session.Stores.Request();
        desk.Session.Stores.Request();
        held.SetResult();
        await first;
        await IdleAsync(desk);
        Assert.Equal(reads + 1, Reads(desk));

        desk.Clock.Advance(TimeSpan.FromMinutes(10));
        await TestDesk.Until(() => Reads(desk) == reads + 2);
        await IdleAsync(desk);
        desk.Clock.Advance(TimeSpan.FromHours(1));
        await IdleAsync(desk);
        Assert.Equal(reads + 2, Reads(desk));
    }

    [AvaloniaFact]
    public async Task Opening_the_app_again_within_10_minutes_waits_for_the_rest_of_the_time()
    {
        using var data = new TemporaryData();
        using (var desk = await DeskAsync(data))
        {
            await LinkAsync(desk);
        }

        using var again = new TestDesk(data);
        await again.StartAsync();
        await IdleAsync(again);
        Assert.Equal(0, Reads(again));

        again.Clock.Advance(TimeSpan.FromMinutes(10));
        await TestDesk.Until(() => Reads(again) == 1);
        await IdleAsync(again);
    }

    [AvaloniaFact]
    public async Task Hours_that_the_site_did_not_get_when_the_game_was_added_go_in_the_next_reading()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);
        var hours = desk.Server.Hours;
        hours.Before = what => what.StartsWith("put ", StringComparison.Ordinal)
            ? Task.FromException(new ApiException(ApiFailure.Offline))
            : Task.CompletedTask;

        var result = await desk.Session.Stores.BringAsync([new EpicPick("alan", "Alan Wake", 1450)]);

        Assert.Equal((1, ApiFailure.Offline), (result.Added, result.Failure));
        hours.Before = _ => Task.CompletedTask;
        Answer(desk, ("Sugar", 600), ("alan", 1450));
        desk.Clock.Advance(TimeSpan.FromMinutes(11));
        await IdleAsync(desk);
        await desk.Session.Stores.UpdateAsync();
        await IdleAsync(desk);
        Assert.Equal(1450, hours.Hours[(hours.Library["Alan Wake"], "epic")]);
    }

    [AvaloniaFact]
    public async Task Two_games_of_the_account_with_the_same_name_give_one_game()
    {
        using var desk = await DeskAsync();
        await LinkAsync(desk);

        var result = await desk.Session.Stores.BringAsync([new EpicPick("one", "Twin", 100), new EpicPick("two", "Twin", 50)]);

        Assert.Equal((1, null), (result.Added, result.Failure));
        var id = desk.Server.Hours.Library["Twin"];
        Assert.Equal([$"put {id} epic 100"], desk.Server.Hours.Sends.Where(what => what.StartsWith($"put {id} ", StringComparison.Ordinal)));
    }

    [AvaloniaFact]
    public async Task A_state_of_the_version_before_is_read_and_gets_the_identity_in_the_next_search()
    {
        using var data = new TemporaryData();
        using (var desk = await DeskAsync(data))
        {
        }

        var path = Assert.Single(Directory.GetFiles(data.Folder.Path, "state.json", SearchOption.AllDirectories));
        var json = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(path))!.AsObject();
        Assert.True(json.Remove("stores") | json.Remove("Stores"));
        foreach (var game in (json["games"] ?? json["Games"])!.AsArray())
        {
            Assert.True(game!.AsObject().Remove("heroic") | game.AsObject().Remove("Heroic"));
        }

        File.WriteAllText(path, json.ToJsonString());

        var state = new LocalState(data.Folder, new MemoryLog());

        Assert.Equal(Rocket, Assert.Single(state.Games).Title);
        Assert.Null(state.Games[0].Heroic);
        Assert.Equal(StoreState.None, state.Stores);
    }
}
