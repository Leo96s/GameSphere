using System.Reflection;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Contract B3, and C1 in what B touches: nothing waits for the server and nothing goes twice.</summary>
[Collection(nameof(TestDesk))]
public sealed class WakingAppIndependentTests
{
    private const int AppId = 504230;

    private static async Task<TestDesk> LinkedAsync()
    {
        var desk = new TestDesk(wakes: true)
            .With(new FoundGame("Celeste", GameStore.Steam, "/pc/home/games/celeste", AppId, 90, false));
        desk.ServerStatus = 204;
        await desk.ImportAsync();
        await TestDesk.Until(() => desk.Kept("Celeste").GameId is not null && !desk.Session.IsSending
            && desk.Session.Library is { IsReading: false });
        return desk;
    }

    private static RunningProgram Running() => new(1, "/steam/reaper", ["reaper", "SteamLaunch", $"AppId={AppId}"]);

    private static async Task PassAsync(TestDesk desk, int seconds)
    {
        for (var done = 0; done < seconds; done += 5)
        {
            desk.Clock.Advance(TimeSpan.FromSeconds(5));
            await desk.Session.Background.TickAsync();
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    [AvaloniaFact]
    public async Task A_game_opened_while_the_server_wakes_counts_from_the_first_second()
    {
        using var desk = await LinkedAsync();
        desk.ServerStatus = 503;
        desk.Wake!.Failed();
        desk.Server.Send = () => Task.FromResult(new SendSummary(ApiFailure.Server));
        var opened = desk.Clock.GetUtcNow();
        desk.Programs.Running = [Running()];
        await desk.Session.Background.TickAsync();

        await PassAsync(desk, 600);

        var session = Assert.Single(desk.Outbox.Sessions);
        Assert.Equal(opened, session.StartedAt);
        Assert.InRange(session.Minutes, 9, 10);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task What_waits_goes_once_when_the_server_answers_also_after_a_pause(bool pauses)
    {
        using var desk = await LinkedAsync();
        var isDown = true;
        var handler = new FakeHandler(request => isDown
            ? FakeHandler.Error(503)
            : FakeHandler.Json("""{"id":1,"unlocked":[]}"""));
        var key = new DeviceKey(new MemoryKeyStore { Saved = "gsd_a" }, ServerAddress.Default);
        var api = new GameSphereApi(handler, ServerAddress.Default, () => "gsd_a", desk.Clock, desk.Wake);
        var sender = new OutboxSender(api, desk.State, desk.Outbox, key, desk.Log);
        desk.Server.Send = () => sender.RunAsync(TestContext.Current.CancellationToken);
        var game = desk.Kept("Celeste").Id;
        desk.Server.Site.Before = _ => isDown
            ? Task.FromException(new ApiException(ApiFailure.Server, status: 503))
            : Task.CompletedTask;
        desk.Outbox.Record(Guid.NewGuid(), game, desk.Clock.GetUtcNow(), 30, isOpen: false);
        desk.Outbox.QueueSave(game, "a.sav", [1, 2], desk.Clock.GetUtcNow(), null, null);
        desk.ServerStatus = 503;

        await desk.Session.Background.SendAsync().WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Assert.True(desk.Session.IsWaking);
        if (pauses)
        {
            desk.Session.Background.Pause();
        }

        await PassAsync(desk, 20);
        // One request, and no other until the server answers.
        var whileDown = handler.Requests.Count;
        // The pause of the person sends what it closed, which is one more try.
        Assert.Equal(pauses ? 2 : 1, whileDown);
        var reads = desk.Server.Site.Asked.Count(what => what == "page 1");
        typeof(LibraryReader).GetMethod("Invalidate", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(desk.Session.Library, null);
        await TestDesk.Until(() => desk.Session.Library is { IsReading: false, Failure: not null });
        reads = desk.Server.Site.Asked.Count(what => what == "page 1");

        isDown = false;
        desk.ServerStatus = 204;
        await PassAsync(desk, 20);
        await TestDesk.Until(() => desk.Outbox.PendingCount == 0);
        await PassAsync(desk, 600);

        // Each of the two is taken once by the server that is up.
        var taken = handler.Requests.Skip(whileDown).Select(request => $"{request.Method} {request.Path}").ToList();
        Assert.True(taken.Count == 2 && taken.Distinct().Count() == 2, string.Join('\n', taken));
        // Once for the server being back, and at most once more for what was then delivered.
        Assert.InRange(desk.Server.Site.Asked.Count(what => what == "page 1"), reads + 1, reads + 2);
    }
}
