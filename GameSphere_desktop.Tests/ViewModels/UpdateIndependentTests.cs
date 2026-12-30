using System.Reflection;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Startup;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Tracking;
using GameSphere_desktop.Updates;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Contract B5 to B10 and C1: what an update or the question could take from the person.</summary>
[Collection(nameof(TestDesk))]
public sealed class UpdateIndependentTests
{
    private static readonly NewVersion New = new("0.2.0", 1024, null);
    private static readonly RunningProgram Hades = new(1, "/steam/reaper", ["reaper", "SteamLaunch", "AppId=1145360"]);

    private static TestDesk Installed(TestDesk? desk = null)
    {
        desk ??= new TestDesk().With(TestDesk.Game("Hades") with { SteamAppId = 1145360 });
        desk.Updater.IsInstalled = true;
        desk.Updater.Found = New;
        return desk;
    }

    private static async Task StartedAsync(TestDesk desk)
    {
        await desk.StartAsync();
        await TestDesk.Until(() => desk.Updater.Checks == 1 && desk.Main.Updates.Step != UpdateStep.Checking);
    }

    // Internal to the app.
    private static void LinkedToEpic(LocalState state) => typeof(LocalState)
        .GetMethod("UpdateStores", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(state, [(Func<StoreState, StoreState>)(stores => stores with { IsEpicLinked = true })]);

    private static Task AdvanceUntil(TestDesk desk, Func<bool> ended) => TestDesk.Until(() =>
    {
        desk.Clock.Advance(TimeSpan.FromSeconds(5));
        return ended();
    });

    private static async Task SettleAsync(TestDesk desk)
    {
        for (var i = 0; i < 40; i++)
        {
            desk.Clock.Advance(TimeSpan.FromSeconds(5));
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    // What the person sees: it waits, and nothing was closed.
    private static async Task WaitsAsync(TestDesk desk, Task updating)
    {
        await TestDesk.Until(() => desk.Main.Updates.IsWaiting || updating.IsCompleted);
        await SettleAsync(desk);
        Assert.Empty(desk.Updater.Applied);
        Assert.Equal(0, desk.Desktop.Quits);
    }

    [AvaloniaFact]
    public async Task A_game_opened_between_the_look_and_the_restart_delays_it()
    {
        using var desk = Installed();
        await StartedAsync(desk);
        await desk.Session.SearchAsync();
        var hasOpened = false;
        desk.Session.Changed += () =>
        {
            if (!hasOpened && desk.State.Settings.UpdatingTo is not null)
            {
                (hasOpened, desk.Programs.Running) = (true, [Hades]);
            }
        };

        var updating = desk.Main.Updates.UpdateCommand.RunAsync();

        await WaitsAsync(desk, updating);
        Assert.True(hasOpened);
        Assert.Equal(UpdateWait.Game, desk.Main.Updates.Wait);

        desk.Main.Updates.CancelCommand.Execute(null);
        await updating;
        Assert.Null(desk.State.Settings.UpdatingTo);
    }

    [AvaloniaFact]
    public async Task A_game_open_on_a_pc_that_is_not_linked_delays_it()
    {
        using var desk = Installed(new TestDesk(isLinked: false, prepare: state =>
            state.Merge([TestDesk.Game("Hades") with { SteamAppId = 1145360 }])));
        desk.Programs.Running = [Hades];
        await StartedAsync(desk);

        var updating = desk.Main.Updates.UpdateCommand.RunAsync();

        await WaitsAsync(desk, updating);
        Assert.Equal(UpdateWait.Game, desk.Main.Updates.Wait);
    }

    [AvaloniaFact]
    public async Task Joining_the_games_of_Epic_is_a_send_and_delays_it()
    {
        var held = new TaskCompletionSource();
        using var desk = Installed(new TestDesk(prepare: state => LinkedToEpic(state)));
        await StartedAsync(desk);
        await SettleAsync(desk);
        desk.Server.Hours.Before = _ => held.Task;
        var bringing = desk.Session.Stores.BringAsync([new EpicPick("alan", "Alan Wake", 1450, IsDecided: true)]);
        await TestDesk.Until(() => desk.Server.Hours.Asked.Any(what => what.StartsWith("import", StringComparison.Ordinal)));

        var updating = desk.Main.Updates.UpdateCommand.RunAsync();

        try
        {
            await WaitsAsync(desk, updating);
        }
        finally
        {
            desk.Main.Updates.CancelCommand.Execute(null);
            held.SetResult();
            await bringing;
        }
    }

    [AvaloniaFact]
    public async Task Removing_the_link_with_Epic_is_a_send_and_delays_it()
    {
        var held = new TaskCompletionSource();
        using var desk = Installed(new TestDesk(prepare: state => LinkedToEpic(state)));
        await StartedAsync(desk);
        await SettleAsync(desk);
        desk.Server.Hours.Before = what => what == "delete epic" ? held.Task : Task.CompletedTask;
        var cutting = desk.Session.Stores.UnlinkEpicAsync();
        await TestDesk.Until(() => desk.Server.Hours.Asked.Contains("delete epic"));

        var updating = desk.Main.Updates.UpdateCommand.RunAsync();

        try
        {
            await WaitsAsync(desk, updating);
        }
        finally
        {
            desk.Main.Updates.CancelCommand.Execute(null);
            held.SetResult();
            await cutting;
        }
    }

    [AvaloniaFact]
    public async Task Repeated_clicks_download_and_install_once()
    {
        using var desk = Installed();
        await StartedAsync(desk);
        var arrived = new TaskCompletionSource();
        desk.Updater.Download = (_, _) => arrived.Task;

        var first = desk.Main.Updates.UpdateCommand.RunAsync();
        var second = desk.Main.Updates.UpdateCommand.RunAsync();
        desk.Main.UpdateFromTrayCommand.Execute(null);
        await desk.Main.Updates.CheckCommand.RunAsync();
        arrived.SetResult();
        await AdvanceUntil(desk, () => first.IsCompleted && second.IsCompleted);

        Assert.Equal((1, 1, 1), (desk.Updater.Downloads, desk.Updater.Applied.Count, desk.Desktop.Quits));
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancelling_or_quitting_while_it_waits_installs_nothing_later(bool isQuit)
    {
        using var desk = Installed();
        await StartedAsync(desk);
        await desk.Session.SearchAsync();
        desk.Programs.Running = [Hades];
        var updating = desk.Main.Updates.UpdateCommand.RunAsync();
        await TestDesk.Until(() => desk.Main.Updates.IsWaiting);

        if (isQuit)
        {
            desk.Session.Dispose();
            desk.Main.Updates.Dispose();
        }
        else
        {
            desk.Main.Updates.CancelCommand.Execute(null);
        }

        desk.Programs.Running = [];
        await AdvanceUntil(desk, () => updating.IsCompleted);
        await SettleAsync(desk);

        Assert.Empty(desk.Updater.Applied);
        Assert.Equal(0, desk.Desktop.Quits);
        Assert.Null(desk.State.Settings.UpdatingTo);
    }

    [AvaloniaFact]
    public async Task A_download_that_stops_moving_is_given_up_and_can_be_tried_again()
    {
        using var desk = Installed();
        await StartedAsync(desk);
        desk.Updater.Download = (_, _) => new TaskCompletionSource().Task;
        var updating = desk.Main.Updates.UpdateCommand.RunAsync();
        await TestDesk.Until(() => desk.Main.Updates.IsDownloading && desk.Updater.Downloads == 1);

        desk.Clock.Advance(TimeSpan.FromMinutes(5));
        await TestDesk.Until(() => updating.IsCompleted);

        Assert.Equal(UpdateFailure.Network, desk.Main.Updates.Failure);
        desk.Updater.Download = (_, _) => Task.CompletedTask;
        await AdvanceUntil(desk, () => desk.Main.Updates.UpdateCommand.RunAsync().IsCompleted && desk.Updater.Applied.Count > 0);
    }

    [AvaloniaFact]
    public async Task An_installation_that_cannot_start_does_not_close_the_app()
    {
        using var desk = Installed();
        await StartedAsync(desk);
        desk.Updater.OnApply = new UpdateException(UpdateFailure.Replace);

        var updating = desk.Main.Updates.UpdateCommand.RunAsync();
        await AdvanceUntil(desk, () => updating.IsCompleted);

        Assert.Equal((UpdateFailure.Replace, 0), (desk.Main.Updates.Failure!.Value, desk.Desktop.Quits));
        Assert.Null(desk.State.Settings.UpdatingTo);
    }

    [AvaloniaTheory]
    [InlineData("0.2.0", "0.1.0", true, false)]
    [InlineData("0.1.0", "0.1.0", false, true)]
    // An older copy opened afterwards is not an update.
    [InlineData("0.1.0", "0.3.0", false, false)]
    public async Task At_the_next_opening_it_says_what_happened(string running, string known, bool isDone, bool isFailed)
    {
        using var desk = Installed(new TestDesk(prepare: state => state.Settings = state.Settings with
        {
            KnownVersion = known, UpdatingTo = isFailed ? "0.2.0" : running == "0.2.0" ? "0.2.0" : null,
        }));
        desk.Updater.Version = running;
        desk.Updater.Found = isFailed ? New : null;

        await StartedAsync(desk);

        Assert.Equal(isDone, desk.Main.Updates.IsNoteDone);
        Assert.Equal(isFailed, desk.Main.Updates.Failure == UpdateFailure.Replace);
        Assert.Null(desk.State.Settings.UpdatingTo);
    }

    [AvaloniaFact]
    public async Task The_question_waits_for_an_open_box_and_then_comes_once()
    {
        using var desk = new TestDesk().With(TestDesk.Game("Hades"));
        desk.Autostart.State = AutostartState.Off;
        desk.Desktop.IsWindowHidden = true;
        await desk.ImportAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        desk.Main.Preferences.UnlinkCommand.Execute(null);
        await TestDesk.Until(() => desk.Main.Dialog is not null);
        var other = desk.Main.Dialog;
        desk.Desktop.IsWindowHidden = false;

        desk.Main.ComeBack();
        Assert.Same(other, desk.Main.Dialog);
        desk.Main.CancelDialogCommand.Execute(null);

        Assert.Equal(desk.Texts[GameSphere_desktop.Localization.TextKey.StartAskTitle], desk.Main.Dialog?.Title);
        desk.Main.CancelDialogCommand.Execute(null);
        Assert.Null(desk.Main.Dialog);
    }
}
