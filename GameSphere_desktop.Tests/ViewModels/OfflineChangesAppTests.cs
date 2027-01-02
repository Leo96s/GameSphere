using Avalonia.Headless.XUnit;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>The changes made without the site, as the person sees them.</summary>
public sealed class OfflineChangesAppTests
{
    private static Task Down(string what) => Task.FromException(new ApiException(ApiFailure.Offline));

    [AvaloniaFact]
    public async Task A_change_without_connection_is_written_first_and_stays_on_the_screen()
    {
        var (desk, edit) = await EditTests.OpenAsync(GameTab.Details);
        using var _ = desk;
        var writtenBefore = false;
        desk.Server.Changes.Before = what =>
        {
            writtenBefore = desk.Outbox.Changes.Count == 1;
            return Down(what);
        };

        edit.Status = edit.Statuses.Single(status => status.Value == "Paused");
        await TestDesk.Until(() => desk.Main.Announcer.Text == desk.Texts[TextKey.ChangeKept]);

        Assert.True(writtenBefore);
        Assert.Equal("Paused", edit.Status!.Value);
        Assert.Equal(1, desk.Session.Waiting.Count);
        // What is kept of the site does not have it.
        Assert.NotEqual(SiteGameStatus.Paused, desk.Server.Site.Games[0].Status);
        await desk.Session.Library.RefreshAsync();
        Assert.Equal(SiteGameStatus.Paused, desk.Session.Library.Library!.Games.Single(game => game.Id == 1).Status);
        Assert.Equal(SiteGameStatus.Paused, new Outbox(desk.Data.Folder, desk.Log).Changes.Single() is { Value: "Paused" }
            ? SiteGameStatus.Paused : SiteGameStatus.Playing);
    }

    [AvaloniaFact]
    public async Task A_newer_choice_made_while_one_is_sent_is_the_one_that_ends_on_the_site()
    {
        var (desk, edit) = await EditTests.OpenAsync(GameTab.Details);
        using var _ = desk;
        var held = new TaskCompletionSource();
        desk.Server.Changes.Before = _ => held.Task;

        edit.Status = edit.Statuses.Single(status => status.Value == "Paused");
        await TestDesk.Until(() => desk.Server.Changes.Asked.Count > 0);
        edit.Status = edit.Statuses.Single(status => status.Value == "Finished");
        Assert.Equal("Finished", desk.Outbox.Changes.Single().Value);
        held.SetResult();

        await TestDesk.Until(() => desk.Outbox.Changes.Count == 0 && desk.Server.Site.Games[0].Status == SiteGameStatus.Finished);
    }

    [AvaloniaFact]
    public async Task A_newer_value_made_elsewhere_is_told_until_the_person_closes_it()
    {
        var (desk, edit) = await EditTests.OpenAsync(GameTab.Details);
        using var _ = desk;
        desk.Server.Changes.Before = _ =>
            Task.FromException(new ApiException(ApiFailure.Rejected, LostChange.Outdated, status: 409));

        edit.Status = edit.Statuses.Single(status => status.Value == "Paused");
        await TestDesk.Until(() => desk.Main.Announcer.Text == desk.Texts[TextKey.ChangeOutdated]);

        Assert.Empty(desk.Outbox.Changes);
        Assert.Single(new Outbox(desk.Data.Folder, desk.Log).Lost);
        desk.Main.Library.BackToLibraryCommand.Execute(null);
        Assert.Equal(
            desk.Texts.With(TextKey.LostOutdated, "Hades", desk.Texts[TextKey.FieldStatus]), desk.Main.Library.NoteText);
        desk.Main.Library.NoteCommand.Execute(null);
        Assert.Empty(desk.Outbox.Lost);
    }

    [AvaloniaFact]
    public async Task Removing_a_game_drops_its_changes_and_unlinking_takes_the_queue()
    {
        var (desk, _) = await EditTests.OpenAsync(GameTab.Details);
        using var __ = desk;
        var now = desk.Clock.GetUtcNow();
        desk.Session.KeepChange(PendingChange.Hours(1, "Hades", 60, now));
        desk.Session.KeepChange(PendingChange.Hours(2, "Other", 60, now));

        await desk.Session.ForgetGameAsync(1);
        Assert.Equal(2, Assert.Single(desk.Outbox.Changes).GameId);

        await desk.Session.UnlinkAsync();
        Assert.Empty(desk.Outbox.Changes);
    }

    [AvaloniaFact]
    public async Task What_an_earlier_link_left_is_held_and_asked_about()
    {
        var (desk, _) = await EditTests.OpenAsync(GameTab.Details);
        using var __ = desk;
        desk.Session.KeepChange(PendingChange.Hours(1, "Hades", 60, desk.Clock.GetUtcNow()));

        desk.Session.Background.Hold();

        Assert.True(Assert.Single(desk.Outbox.Changes).IsHeld);
        var row = Assert.Single(desk.Session.Background.Pending, item => item.IsHeld);
        Assert.Equal(("Hades", 1), (row.Title, row.Changes));
    }
}
