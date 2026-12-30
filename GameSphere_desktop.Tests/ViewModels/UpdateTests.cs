using Avalonia.Headless.XUnit;
using GameSphere_desktop.Updates;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Contract B and F2: looking, downloading, and restarting only when nothing would be lost.</summary>
[Collection(nameof(TestDesk))]
public sealed class UpdateTests
{
    private static readonly NewVersion New = new("0.2.0", 78 * 1024 * 1024, "[pt]\nMelhor.\n[en]\nBetter.");

    private static TestDesk Installed()
    {
        var desk = new TestDesk();
        desk.Updater.IsInstalled = true;
        return desk;
    }

    // Something of the opening can still be going on, and then it looks again a few seconds later.
    private static async Task EndsAsync(TestDesk desk, Task work)
    {
        await EndsAsync(desk, () => work.IsCompleted);
        await work;
    }

    private static Task EndsAsync(TestDesk desk, Func<bool> ended) => TestDesk.Until(() =>
    {
        desk.Clock.Advance(TimeSpan.FromSeconds(5));
        return ended();
    });

    private static Task<TestDesk> StartedAsync(TestDesk desk) => StartedAsync(desk, New);

    private static async Task<TestDesk> StartedAsync(TestDesk desk, NewVersion? found)
    {
        desk.Updater.Found = found;
        await desk.StartAsync();
        await TestDesk.Until(() => desk.Updater.Checks == 1 && desk.Main.Updates.Step != UpdateStep.Checking);
        return desk;
    }

    [AvaloniaFact]
    public async Task A_copy_that_was_not_installed_never_looks()
    {
        using var desk = new TestDesk();

        await desk.StartAsync();
        await desk.Main.Updates.CheckCommand.RunAsync();

        Assert.Equal(0, desk.Updater.Checks);
        Assert.True(desk.Main.Updates.IsNotInstalled);
        Assert.False(desk.Main.Updates.HasNews);
    }

    [AvaloniaFact]
    public async Task At_each_opening_a_new_version_is_told_and_nothing_is_downloaded()
    {
        using var desk = await StartedAsync(Installed());
        var updates = desk.Main.Updates;

        Assert.True(updates.IsAvailable);
        Assert.Equal(["Melhor."], updates.Changes);
        Assert.True(desk.Main.Library.ShowsUpdateNote);
        Assert.Contains(desk.Main.TrayEntries, entry => entry.Action == TrayAction.Update);
        Assert.Equal(0, desk.Updater.Downloads);

        updates.LaterCommand.Execute(null);

        Assert.False(desk.Main.Library.ShowsUpdateNote);
        Assert.True(updates.IsAvailable);
    }

    [AvaloniaFact]
    public async Task Without_a_connection_only_a_look_by_hand_says_so()
    {
        using var desk = Installed();
        desk.Updater.Check = () => Task.FromException<NewVersion?>(new HttpRequestException("No connection."));
        await StartedAsync(desk, null);

        Assert.Null(desk.Main.Updates.Failure);
        Assert.False(desk.Main.Updates.HasUrgentNote);

        await desk.Main.Updates.CheckCommand.RunAsync();

        Assert.Equal(UpdateFailure.Search, desk.Main.Updates.Failure);
        Assert.False(desk.Main.Updates.HasUrgentNote);
    }

    [AvaloniaFact]
    public async Task A_look_that_never_answers_is_given_up()
    {
        using var desk = Installed();
        var never = new TaskCompletionSource<NewVersion?>();
        desk.Updater.Check = () => never.Task;
        await desk.StartAsync();

        await TestDesk.Until(() => desk.Clock.Waits.Contains(TimeSpan.FromSeconds(30)));
        desk.Clock.Advance(TimeSpan.FromSeconds(30));

        await TestDesk.Until(() => desk.Main.Updates.Step == UpdateStep.Rest);
    }

    [AvaloniaFact]
    public async Task With_nothing_in_the_way_it_installs_and_quits()
    {
        using var desk = await StartedAsync(Installed());
        desk.Desktop.IsWindowHidden = true;

        await EndsAsync(desk, desk.Main.Updates.UpdateCommand.RunAsync());

        Assert.Equal(["--data", desk.Data.Folder.Path, "--background"], Assert.Single(desk.Updater.Applied));
        Assert.Equal(1, desk.Desktop.Quits);
        Assert.Equal("0.2.0", desk.State.Settings.UpdatingTo);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_open_game_delays_it_also_while_paused(bool isPaused)
    {
        using var desk = await StartedAsync(Installed().With(TestDesk.Game("Hades") with { SteamAppId = 1145360 }));
        await desk.Session.SearchAsync();
        if (isPaused)
        {
            desk.Main.TogglePauseCommand.Execute(null);
        }

        desk.Programs.Running = [new(1, "/steam/reaper", ["reaper", "SteamLaunch", "AppId=1145360"])];
        var updating = desk.Main.Updates.UpdateCommand.RunAsync();
        await TestDesk.Until(() => desk.Main.Updates.IsWaiting);

        Assert.Equal(UpdateWait.Game, desk.Main.Updates.Wait);
        Assert.Contains("Hades", desk.Main.Updates.ReadyText);
        Assert.Empty(desk.Updater.Applied);

        desk.Programs.Running = [];
        await EndsAsync(desk, updating);

        Assert.Single(desk.Updater.Applied);
    }

    [AvaloniaFact]
    public async Task A_question_being_saved_delays_it_and_it_can_be_cancelled()
    {
        using var desk = await StartedAsync(Installed());
        var saving = new TaskCompletionSource<ChangeOutcome<int>?>();
        var change = desk.Session.Changes.RunAsync(1, async (_, _) => (await saving.Task) is null ? 0 : 1);

        var updating = desk.Main.Updates.UpdateCommand.RunAsync();
        await TestDesk.Until(() => desk.Main.Updates.IsWaiting);
        Assert.Equal(UpdateWait.Box, desk.Main.Updates.Wait);

        desk.Main.Updates.CancelCommand.Execute(null);
        await updating;

        Assert.True(desk.Main.Updates.IsAvailable);
        Assert.Empty(desk.Updater.Applied);
        saving.SetResult(null);
        await change;
    }

    [AvaloniaTheory]
    [InlineData(UpdateFailure.Network)]
    [InlineData(UpdateFailure.Match)]
    [InlineData(UpdateFailure.Space)]
    public async Task A_failed_download_keeps_this_version_and_can_be_tried_again(UpdateFailure failure)
    {
        using var desk = await StartedAsync(Installed());
        var works = desk.Updater.Download;
        desk.Updater.Download = (_, _) => Task.FromException(new UpdateException(failure));

        await EndsAsync(desk, desk.Main.Updates.UpdateCommand.RunAsync());

        Assert.Equal(failure, desk.Main.Updates.Failure);
        Assert.Contains("0.1.0", desk.Main.Updates.FailureText);
        Assert.True(desk.Main.Library.ShowsUpdateNote);
        Assert.Equal(0, desk.Desktop.Quits);

        desk.Updater.Download = works;
        desk.Main.Updates.RetryCommand.Execute(null);
        await EndsAsync(desk, () => desk.Desktop.Quits == 1);
    }

    [AvaloniaFact]
    public async Task Cancelling_the_download_stops_it()
    {
        using var desk = await StartedAsync(Installed());
        desk.Updater.Download = (progress, token) =>
        {
            progress(45);
            return Task.Delay(Timeout.InfiniteTimeSpan, token);
        };

        var updating = desk.Main.Updates.UpdateCommand.RunAsync();
        await TestDesk.Until(() => desk.Main.Updates.Ratio > 0);
        Assert.Equal("45% de 78 MB", desk.Main.Updates.DownloadAmount);
        desk.Main.Updates.CancelCommand.Execute(null);
        await updating;

        Assert.True(desk.Main.Updates.IsAvailable);
        Assert.Contains("0.1.0", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task A_folder_that_cannot_be_written_is_found_before_closing()
    {
        using var desk = await StartedAsync(Installed());
        desk.Updater.IsWritable = false;

        await EndsAsync(desk, desk.Main.Updates.UpdateCommand.RunAsync());

        Assert.Equal(UpdateFailure.Replace, desk.Main.Updates.Failure);
        Assert.Equal(0, desk.Desktop.Quits);
        Assert.Null(desk.State.Settings.UpdatingTo);
    }

    [AvaloniaFact]
    public async Task One_that_did_not_replace_the_app_is_said_at_the_next_opening()
    {
        using var desk = Installed();
        desk.State.Settings = desk.State.Settings with { UpdatingTo = "0.2.0", KnownVersion = "0.1.0" };

        await StartedAsync(desk);

        Assert.Equal(UpdateFailure.Replace, desk.Main.Updates.Failure);
        Assert.Null(desk.State.Settings.UpdatingTo);
        Assert.False(desk.Main.Updates.IsNoteDone);
    }

    [AvaloniaFact]
    public async Task After_an_update_the_new_version_is_said_once()
    {
        using var desk = Installed();
        desk.Updater.Version = "0.2.0";
        desk.State.Settings = desk.State.Settings with { UpdatingTo = "0.2.0", KnownVersion = "0.1.0" };
        await StartedAsync(desk, null);
        var updates = desk.Main.Updates;

        Assert.True(updates.IsNoteDone);
        Assert.Contains("0.2.0", updates.NoteText);
        Assert.NotEmpty(updates.Changes);
        // Not seen until it was on the screen.
        Assert.Equal("0.1.0", desk.State.Settings.KnownVersion);

        updates.DoneShown();

        Assert.Equal("0.2.0", desk.State.Settings.KnownVersion);
    }
}
