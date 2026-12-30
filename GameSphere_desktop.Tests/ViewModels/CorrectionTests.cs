using Avalonia.Headless.XUnit;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Startup;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.Updates;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>The corrections of the review: what must never be lost by closing, and what the person sees.</summary>
[Collection(nameof(TestDesk))]
public sealed class CorrectionTests
{
    private static readonly NewVersion New = new("0.2.0", 1024, null);

    private static TestDesk Installed(TestDesk desk)
    {
        desk.Updater.IsInstalled = true;
        desk.Updater.Found = New;
        return desk;
    }

    private static async Task<TestDesk> StartedAsync(TestDesk desk)
    {
        await Installed(desk).StartAsync();
        await TestDesk.Until(() => desk.Updater.Checks == 1 && desk.Main.Updates.Step != UpdateStep.Checking);
        return desk;
    }

    private static Task AdvanceUntil(TestDesk desk, Func<bool> ended) => TestDesk.Until(() =>
    {
        desk.Clock.Advance(TimeSpan.FromSeconds(5));
        return ended();
    });

    private static async Task<Task> WaitingAsync(TestDesk desk, UpdateWait why)
    {
        var updating = desk.Main.Updates.UpdateCommand.RunAsync();
        await TestDesk.Until(() => desk.Main.Updates.IsWaiting || updating.IsCompleted);
        // What the opening left going passes first.
        await AdvanceUntil(desk, () => updating.IsCompleted || desk.Main.Updates.Wait == why);
        Assert.Equal(why, desk.Main.Updates.Wait);
        Assert.Empty(desk.Updater.Applied);
        return updating;
    }

    private static async Task CancelAsync(TestDesk desk, Task updating)
    {
        desk.Main.Updates.CancelCommand.Execute(null);
        await updating;
    }

    private static async Task InstallsAsync(TestDesk desk, Task updating)
    {
        await AdvanceUntil(desk, () => updating.IsCompleted);
        Assert.Single(desk.Updater.Applied);
    }

    [AvaloniaTheory]
    [InlineData("contact")]
    [InlineData("add")]
    [InlineData("validate")]
    public async Task Text_that_is_not_saved_delays_it(string where)
    {
        var desk = new TestDesk().With(TestDesk.Game("Hades"), TestDesk.Game("Loose", store: GameStore.Folder));
        using var _ = Installed(desk);
        await desk.ImportAsync();
        Action write, erase;
        switch (where)
        {
            case "contact":
                desk.Main.ShowContact();
                (write, erase) = (() => desk.Main.Contact.Message = "Um erro ao abrir.", () => desk.Main.Contact.Message = " ");
                break;
            case "add":
                desk.Main.ShowAddGame();
                (write, erase) = (() => desk.Main.AddGame.Title = "Tunic", () => desk.Main.AddGame.Title = "");
                break;
            default:
                desk.Main.ShowValidate();
                var row = Assert.Single(desk.Main.Validate.Rows);
                (write, erase) = (() => row.Name = "Outro nome", () => row.Name = "Loose");
                break;
        }

        write();
        var updating = await WaitingAsync(desk, UpdateWait.Text);
        Assert.Contains(desk.Texts[TextKey.WaitText], desk.Main.Updates.ReadyText);

        erase();

        await InstallsAsync(desk, updating);
    }

    [AvaloniaTheory]
    [InlineData(GameTab.Details)]
    [InlineData(GameTab.Hours)]
    public async Task A_review_or_hours_not_saved_delay_it_also_after_leaving_the_page(GameTab tab)
    {
        var (desk, edit) = await EditTests.OpenAsync(tab);
        using var _ = Installed(desk);
        if (tab == GameTab.Details)
        {
            edit.Review = "Ainda a escrever.";
        }
        else
        {
            edit.Hours = "12";
        }

        var updating = await WaitingAsync(desk, UpdateWait.Text);
        await CancelAsync(desk, updating);
        // Another section hides the page, and what was written is still there.
        desk.Main.IsPreferences = true;
        updating = await WaitingAsync(desk, UpdateWait.Text);
        await CancelAsync(desk, updating);
        // Closing the page leaves no draft of what was never sent; hours put back as they were are not a change.
        desk.Main.ShowLibraryCommand.Execute(null);
        desk.Main.ShowLibraryCommand.Execute(null);

        await InstallsAsync(desk, desk.Main.Updates.UpdateCommand.RunAsync());
    }

    [AvaloniaTheory]
    [InlineData("key", 1)]
    [InlineData("not linked", 1)]
    [InlineData("lost at the opening", 1)]
    [InlineData("fine", 0)]
    [InlineData("lost later", 0)]
    public async Task Opened_in_the_background_only_an_error_shows_the_window(string what, int shown)
    {
        using var desk = new TestDesk(isLinked: what != "not linked");
        desk.Desktop.IsWindowHidden = true;
        desk.Server.OnLoadKey = what == "key" ? new KeyStoreException("Locked.") : null;
        desk.Server.OnCheck = what == "lost at the opening" ? new ApiException(ApiFailure.Unauthorized) : null;

        await desk.Main.StartAsync(inBackground: true);
        if (what == "lost at the opening")
        {
            await TestDesk.Until(() => !desk.Session.IsLinked);
        }
        else if (what is "fine" or "lost later")
        {
            await TestDesk.Until(() => desk.Server.Checks > 0 && !desk.Session.IsSending);
        }

        if (what == "lost later")
        {
            desk.Clock.Advance(TimeSpan.FromHours(1));
            desk.Server.Send = () => Task.FromResult(new SendSummary(ApiFailure.Unauthorized));
            desk.With(TestDesk.Game("Hades"));
            await desk.Session.SearchAsync();
            desk.Outbox.Record(Guid.NewGuid(), desk.Kept("Hades").Id, desk.Clock.GetUtcNow(), 10, isOpen: false);
            await desk.Session.Background.SendAsync();
            await TestDesk.Until(() => !desk.Session.IsLinked);
        }

        Assert.Equal(shown, desk.Desktop.Shown);
    }

    [AvaloniaFact]
    public async Task A_pc_that_is_not_linked_sees_the_update_and_can_try_again()
    {
        using var desk = await StartedAsync(new TestDesk(isLinked: false));
        Assert.True(desk.Link.Updates?.HasNote);
        desk.Updater.Download = (_, _) => Task.FromException(new UpdateException(UpdateFailure.Network));

        await desk.Main.Updates.UpdateCommand.RunAsync();

        Assert.Contains(desk.Main.TrayEntries, entry => entry.Action == TrayAction.Update);
        desk.Main.ShowVersionCommand.Execute(null);
        Assert.Same(desk.Link, desk.Main.Screen);
        Assert.True(desk.Link.Updates!.HasNote);
    }

    [AvaloniaFact]
    public async Task Unlinking_is_work_until_it_ends()
    {
        using var desk = await StartedAsync(new TestDesk());
        desk.Server.Unlinking = new TaskCompletionSource();
        desk.Main.Preferences.UnlinkCommand.Execute(null);
        var unlinking = desk.Main.ConfirmDialogCommand.RunAsync();
        await TestDesk.Until(() => desk.Server.Unlinks == 1);

        var updating = await WaitingAsync(desk, UpdateWait.Box);

        desk.Server.Unlinking.SetResult();
        await unlinking;
        await InstallsAsync(desk, updating);
    }

    [AvaloniaFact]
    public async Task Keeping_a_downloaded_save_is_work_until_it_ends()
    {
        var (desk, edit) = await EditTests.OpenAsync(GameTab.Saves);
        using var _ = Installed(desk);
        await TestDesk.Until(() => edit.Versions.Count > 0);
        desk.Desktop.Choosing = new TaskCompletionSource<string?>();
        var keeping = edit.Versions[0].DownloadCommand.RunAsync();

        var updating = await WaitingAsync(desk, UpdateWait.Box);

        desk.Desktop.Choosing.SetResult(null);
        await keeping;
        await InstallsAsync(desk, updating);
    }

    [AvaloniaFact]
    public async Task The_question_of_the_start_waits_for_the_question_on_the_screen()
    {
        using var desk = new TestDesk().With(TestDesk.Game("Hades"));
        desk.Autostart.State = AutostartState.Off;
        desk.Desktop.IsWindowHidden = true;
        await desk.ImportAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        desk.Queue("Hades", 30);
        desk.Outbox.Hold();
        desk.Session.Background.Resume();
        desk.Main.Library.NoteCommand.Execute(null);
        Assert.True(desk.Main.Library.ShowsHeld);
        desk.Desktop.IsWindowHidden = false;

        desk.Main.ComeBack();
        Assert.Null(desk.Main.Dialog);
        desk.Main.ShowLibraryCommand.Execute(null);

        Assert.Equal(desk.Texts[TextKey.StartAskTitle], desk.Main.Dialog?.Title);
    }

    [AvaloniaFact]
    public async Task While_it_waits_again_nothing_says_it_is_installing()
    {
        using var desk = await StartedAsync(new TestDesk().With(TestDesk.Game("Hades") with { SteamAppId = 1145360 }));
        await desk.Session.SearchAsync();
        var hasOpened = false;
        desk.Session.Changed += () =>
        {
            if (!hasOpened && desk.State.Settings.UpdatingTo is not null)
            {
                (hasOpened, desk.Programs.Running) =
                    (true, [new(1, "/steam/reaper", ["reaper", "SteamLaunch", "AppId=1145360"])]);
            }
        };

        var updating = await WaitingAsync(desk, UpdateWait.Game);

        Assert.True(hasOpened);
        Assert.Null(desk.State.Settings.UpdatingTo);
        await CancelAsync(desk, updating);
    }

    [AvaloniaFact]
    public async Task Another_exchange_with_the_site_is_said_as_such()
    {
        using var desk = await StartedAsync(new TestDesk());
        var held = new TaskCompletionSource();
        var reading = desk.Session.Account.RunAsync(async (_, _) =>
        {
            await held.Task;
            return 1;
        });
        desk.Server.Others.Before = _ => held.Task;
        var asking = desk.Session.Account.RunAsync((site, token) => site.PcsAsync(token));

        var updating = await WaitingAsync(desk, UpdateWait.Site);

        Assert.Contains("Estamos a trocar dados com o site. Atualizamos quando acabar.", desk.Main.Updates.ReadyText);
        held.SetResult();
        await asking;
        await reading;
        await InstallsAsync(desk, updating);
    }

    [AvaloniaTheory]
    [InlineData(UpdateWait.Save)]
    [InlineData(UpdateWait.Send)]
    [InlineData(UpdateWait.Search)]
    [InlineData(UpdateWait.Link)]
    public async Task Each_reason_delays_it_until_it_ends(UpdateWait why)
    {
        var held = new TaskCompletionSource();
        var desk = why == UpdateWait.Save ? await BackgroundScene.OpenAsync()
            : new TestDesk(isLinked: why != UpdateWait.Link).With(TestDesk.Game("Hades"));
        using var _ = desk;
        Task going = Task.CompletedTask;
        Installed(desk);
        if (why != UpdateWait.Save)
        {
            await desk.StartAsync();
        }

        await TestDesk.Until(() => desk.Main.Updates.Step != UpdateStep.Checking);

        switch (why)
        {
            case UpdateWait.Save:
                await desk.PlayAsync("Hades");
                await desk.CloseGamesAsync();
                break;
            case UpdateWait.Send:
                await desk.Session.SearchAsync();
                desk.Server.Send = async () =>
                {
                    await held.Task;
                    return new SendSummary();
                };
                desk.QueueSave("Hades");
                going = desk.Session.Background.SendAsync();
                break;
            case UpdateWait.Search:
                desk.Finder.Hold();
                going = desk.Session.SearchAsync();
                break;
            default:
                desk.Server.Pair = async _ =>
                {
                    await held.Task;
                    return PairingOutcome.Expired;
                };
                going = desk.Link.LinkCommand.RunAsync();
                break;
        }

        var updating = await WaitingAsync(desk, why);

        if (why == UpdateWait.Search)
        {
            desk.Finder.Finish();
        }

        held.SetResult();
        await going;
        await InstallsAsync(desk, updating);
    }

    [AvaloniaTheory]
    [InlineData(UpdateWait.World)]
    [InlineData(UpdateWait.SaveCopy)]
    public async Task A_copy_being_made_delays_it(UpdateWait why)
    {
        using var desk = await CopyScene.OpenAsync();
        Installed(desk);
        var minecraft = desk.Kept(MinecraftSource.Title);
        var worlds = await desk.Session.MinecraftWorldsAsync();
        var game = desk.Kept(CopyScene.Big);
        desk.Clock.Advance(TimeSpan.FromMinutes(1));
        var copying = Task.CompletedTask;
        await desk.HoldCopyAsync(
            () =>
            {
                desk.Session.Copies.Request(why == UpdateWait.World
                    ? new CopyRequest(worlds[0].Key, CopyKind.World, minecraft.Id, worlds[0].Name, "x", worlds[0].Path)
                    : CopyRequest.OfSave(game.Id, game.Title, game.SaveChoice!.Path!));
                copying = desk.Session.Copies.Retry();
            },
            () => desk.Session.Copies.Progress is not null);

        var updating = await WaitingAsync(desk, why);

        desk.CopyDisk.Set();
        await copying;
        await InstallsAsync(desk, updating);
    }
}
