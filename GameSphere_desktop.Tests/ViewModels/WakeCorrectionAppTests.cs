using System.Net.Http;
using System.Reflection;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>What the app does with a server that is awake and keeps failing, and what it says while one wakes.</summary>
[Collection(nameof(TestDesk))]
public sealed class WakeCorrectionAppTests
{
    private static async Task<TestDesk> LinkedAsync(bool wakes)
    {
        var desk = new TestDesk(wakes: wakes)
            .With(new FoundGame("Celeste", GameStore.Steam, "/pc/home/games/celeste", 504230, 90, false));
        desk.ServerStatus = 204;
        await desk.ImportAsync();
        await TestDesk.Until(() => desk.Kept("Celeste").GameId is not null && !desk.Session.IsSending
            && desk.Session.Library is { IsReading: false });
        return desk;
    }

    private static async Task HalfAnHourAsync(TestDesk desk)
    {
        for (var done = 0; done < 1800; done += 5)
        {
            desk.Clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(8, TestContext.Current.CancellationToken);
        }
    }

    private static async Task<int> UploadsAsync(bool wakes)
    {
        using var desk = await LinkedAsync(wakes);
        var handler = new FakeHandler(_ => FakeHandler.Error(502));
        var key = new DeviceKey(new MemoryKeyStore { Saved = "gsd_a" }, ServerAddress.Default);
        var api = new GameSphereApi(handler, ServerAddress.Default, () => "gsd_a", desk.Clock, desk.Wake);
        var sender = new OutboxSender(api, desk.State, desk.Outbox, key, desk.Log);
        desk.Server.Send = () => sender.RunAsync(TestContext.Current.CancellationToken);
        desk.Outbox.QueueSave(desk.Kept("Celeste").Id, "a.sav", [1, 2], desk.Clock.GetUtcNow(), null, null);

        await desk.Session.Background.SendAsync();
        await HalfAnHourAsync(desk);
        // One for each request that failed for the first time: the upload, and then the look for what arrived.
        Assert.InRange(desk.Probes.Requests.Count, 0, 2);
        return handler.Requests.Count;
    }

    private static async Task<int> ReadingsAsync(bool wakes, bool timesOut)
    {
        using var desk = await LinkedAsync(wakes);
        var handler = new FakeHandler(async Task<HttpResponseMessage> (request) =>
        {
            if (timesOut)
            {
                await Task.Delay(Timeout.Infinite, request.Token);
            }

            return FakeHandler.Error(502);
        });
        desk.Server.OtherLibrary = new GameSphereApi(handler, ServerAddress.Default, () => "gsd_a", desk.Clock, desk.Wake);

        _ = desk.Session.Library.RefreshAsync();
        await HalfAnHourAsync(desk);
        // One for each request that failed for the first time: the upload, and then the look for what arrived.
        Assert.InRange(desk.Probes.Requests.Count, 0, 2);
        return handler.Requests.Count;
    }

    // Two wakings at most on top of the normal pace, which grows from one to fifteen minutes.
    private static void AssertNormalPace(int with, int without) =>
        Assert.True(with <= without + 5, $"{with} requests, and {without} at the normal pace.");

    [AvaloniaFact]
    public async Task A_save_that_keeps_failing_with_the_server_awake_goes_at_the_normal_pace() =>
        AssertNormalPace(await UploadsAsync(wakes: true), await UploadsAsync(wakes: false));

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_reading_that_keeps_failing_with_the_server_awake_goes_at_the_normal_pace(bool timesOut) =>
        AssertNormalPace(await ReadingsAsync(wakes: true, timesOut), await ReadingsAsync(wakes: false, timesOut));

    [AvaloniaFact]
    public async Task The_waking_note_shows_over_the_kept_library_before_anything_failed()
    {
        using var desk = await LinkedAsync(wakes: true);
        var library = desk.Main.Library;
        Assert.False(library.HasNote);

        desk.Wake!.Failed();

        Assert.True(library.HasNote);
        Assert.StartsWith("O servidor está a acordar.", library.NoteText);
        Assert.NotEmpty(library.Cards);
    }

    // Asking for the code finds no server until the test says otherwise.
    private static async Task<(TestDesk, Func<int>)> AskingAsync(Func<TestDesk, bool> isDown)
    {
        var desk = new TestDesk(isLinked: false, wakes: true);
        var asked = 0;
        desk.Server.AskCode = _ =>
        {
            asked++;
            if (!isDown(desk))
            {
                return Task.CompletedTask;
            }

            desk.Wake!.Failed("POST code");
            return Task.FromException(new ApiException(ApiFailure.Server, status: 503));
        };
        desk.Server.Pair = async token =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return default;
        };
        await desk.Main.StartAsync();
        _ = desk.Link.LinkCommand.RunAsync();
        await TestDesk.Until(() => desk.Link.Step != LinkStep.Asking && desk.Link.Step != LinkStep.Start);
        return (desk, () => asked);
    }

    [AvaloniaFact]
    public async Task Linking_says_that_the_server_wakes_and_asks_for_the_code_again_by_itself()
    {
        var (desk, asked) = await AskingAsync(found => found.ServerStatus == 503);
        using var _ = desk;
        Assert.Equal("O servidor está a acordar", desk.Link.Title);

        desk.ServerStatus = 204;
        desk.Clock.Advance(TimeSpan.FromSeconds(5));

        await TestDesk.Until(() => desk.Link.Step == LinkStep.Waiting);
        Assert.Equal(2, asked());
        desk.Link.CancelCommand.Execute(null);
    }

    [AvaloniaFact]
    public async Task Linking_asks_again_only_once()
    {
        var (desk, asked) = await AskingAsync(_ => true);
        using var _ = desk;

        desk.ServerStatus = 204;
        desk.Clock.Advance(TimeSpan.FromSeconds(5));
        await TestDesk.Until(() => desk.Link.Step == LinkStep.ServerFailed);

        Assert.Equal(2, asked());
    }

    [AvaloniaFact]
    public async Task Linking_says_the_usual_message_after_the_two_minutes()
    {
        var (desk, asked) = await AskingAsync(_ => true);
        using var _ = desk;

        for (var second = 0; second < 200; second += 5)
        {
            desk.Clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        await TestDesk.Until(() => desk.Link.Step == LinkStep.ServerFailed);
        Assert.Equal(1, asked());
    }
}
