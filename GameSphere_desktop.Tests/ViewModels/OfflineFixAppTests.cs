using Avalonia.Headless.XUnit;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>What the person is told when the sending of a change did not go as asked.</summary>
public sealed class OfflineFixAppTests
{
    [AvaloniaFact]
    public async Task A_review_that_the_round_saw_refused_is_not_said_to_be_saved()
    {
        var (desk, edit) = await EditTests.OpenAsync(GameTab.Details);
        using var _ = desk;
        edit.Review = "Mine";
        // Another sending has the turn of the game; the round then sends the review first and hears no.
        var held = new TaskCompletionSource();
        var other = new FakeEditSite(desk.Server.Site) { Before = _ => held.Task };
        desk.Outbox.QueueChange(PendingChange.Status(1, "Hades", SiteGameStatus.Paused, desk.Clock.GetUtcNow()));
        var turn = ChangeSending.SendAsync(
            other, desk.Outbox, 1, ChangeField.Status, false, TestContext.Current.CancellationToken);
        var saving = edit.SaveReviewCommand.RunAsync();
        await TestDesk.Until(() => desk.Outbox.Changes.Any(change => change.Field == ChangeField.Review));
        desk.Outbox.ChangeRefused(
            desk.Outbox.Changes.Single(change => change.Field == ChangeField.Review), LostChange.Outdated, isTold: true);
        held.SetResult();
        await turn;
        await saving;

        Assert.Equal(desk.Texts[TextKey.ChangeOutdated], edit.ReviewError);
        Assert.NotEqual(desk.Texts[TextKey.ReviewSaved], desk.Main.Announcer.Text);
        Assert.Equal("Mine", edit.Review);
    }

    [AvaloniaFact]
    public async Task A_change_that_could_not_be_written_and_had_no_answer_is_said_not_saved()
    {
        var (desk, edit) = await EditTests.OpenAsync(GameTab.Details);
        using var _ = desk;
        // A folder in the place of the file makes every write fail.
        File.Delete(desk.Data.Folder.FilePath("outbox.json"));
        var blocked = Directory.CreateDirectory(desk.Data.Folder.FilePath("outbox.json"));
        desk.Server.Changes.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));
        edit.Review = "Mine";

        await edit.SaveReviewCommand.RunAsync();

        Assert.Equal(desk.Texts[TextKey.ChangeNotKept], edit.ReviewError);
        Assert.Equal("Mine", edit.Review);
        Assert.Single(desk.Server.Changes.Asked);

        // The next look writes it, without another change.
        blocked.Delete();
        desk.Clock.Advance(TimeSpan.FromSeconds(5));
        await desk.Session.Background.TickAsync();
        Assert.Single(new Outbox(desk.Data.Folder, desk.Log).Changes);
    }
}
