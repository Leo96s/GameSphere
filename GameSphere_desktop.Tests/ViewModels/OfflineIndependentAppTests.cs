using Avalonia.Headless.XUnit;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Cases taken from the contract of the offline mode, as the person sees them.</summary>
[Collection(nameof(TestDesk))]
public sealed class OfflineIndependentAppTests
{
    public OfflineIndependentAppTests() => Texts.Shared.Language = Language.Portuguese;

    private static Task Down(string what) => Task.FromException(new ApiException(ApiFailure.Offline));

    [AvaloniaTheory]
    [InlineData(Language.Portuguese, "Guardado neste PC", "Por enviar: 1 coisa, desde", "Por enviar: 2 coisas, desde")]
    [InlineData(Language.English, "Kept on this PC", "Still to be sent: 1 thing, since", "Still to be sent: 2 things, since")]
    public async Task What_waits_is_said_in_both_languages(Language language, string kept, string one, string two)
    {
        var (desk, edit) = await EditTests.OpenAsync(GameTab.Details);
        using var _ = desk;
        Texts.Shared.Language = language;
        desk.Server.Changes.Before = Down;
        desk.Server.Site.Before = Down;

        edit.Status = edit.Statuses.Single(status => status.Value == "Paused");
        await TestDesk.Until(() => desk.Main.Announcer.Text?.StartsWith(kept, StringComparison.Ordinal) == true);
        await desk.Session.Library.RefreshAsync();
        desk.Main.Library.BackToLibraryCommand.Execute(null);

        Assert.Contains(one, $"{desk.Main.Library.SiteNote} {desk.Main.Library.NoteText}");
        desk.Session.KeepChange(PendingChange.Hours(2, "Other", 5, desk.Clock.GetUtcNow()));
        Assert.Contains(two, $"{desk.Main.Library.SiteNote} {desk.Main.Library.NoteText}");
        desk.Main.IsPreferences = true;
        Assert.StartsWith(two, desk.Main.Preferences.WaitingText);
        Texts.Shared.Language = Language.Portuguese;
    }

    [AvaloniaFact]
    public async Task After_a_restart_the_waiting_values_are_over_an_older_reading_of_the_site()
    {
        var (first, edit) = await EditTests.OpenAsync(GameTab.Details);
        using var _ = first;
        first.Server.Changes.Before = Down;
        edit.Status = edit.Statuses.Single(status => status.Value == "Paused");
        await TestDesk.Until(() => first.Main.Announcer.Text == first.Texts[TextKey.ChangeKept]);
        var now = first.Clock.GetUtcNow();
        first.Session.KeepChange(PendingChange.Colour(1, "Hades", SiteCardColor.Red, now));
        first.Session.KeepChange(PendingChange.Review(1, "Hades", 9, "mine", now));
        first.Session.KeepChange(PendingChange.Hours(1, "Hades", 4321, now));
        var older = first.Server.Site.Games.ToList();
        first.Session.Dispose();

        using var second = new TestDesk(first.Data);
        second.Server.Site.Games.Clear();
        second.Server.Site.Games.AddRange(older);
        second.Server.Changes.Before = Down;
        await second.StartAsync();
        await TestDesk.Until(() => second.Session.Library.Library is not null && !second.Session.Library.IsReading);
        await second.Session.Library.RefreshAsync();

        var game = second.Session.Library.Library!.Games.Single(found => found.Id == 1);
        Assert.Equal(
            (SiteGameStatus.Paused, SiteCardColor.Red, 9, "mine", (int?)4321),
            (game.Status, game.CardColor, game.Review!.Score, game.Review.Text, game.PlayTime.Minutes));
        Assert.Equal(4, second.Session.Waiting.Count);
    }

    [AvaloniaFact]
    public async Task Two_conflicts_name_both_and_stay_after_a_restart()
    {
        var (first, edit) = await EditTests.OpenAsync(GameTab.Details);
        using var _ = first;
        first.Server.Changes.Before = _ => Task.FromException(new ApiException(ApiFailure.Rejected, LostChange.Outdated, status: 409));
        edit.Status = edit.Statuses.Single(status => status.Value == "Paused");
        await TestDesk.Until(() => first.Outbox.Lost.Count == 1 && !first.Session.Changes.IsBusy(1) && !first.Session.Library.IsReadingGame);
        edit.Review = "mine";
        edit.Scores[0].IsChosen = true;
        edit.SaveReviewCommand.Execute(null);
        await TestDesk.Until(() => first.Outbox.Lost.Count == 2);
        first.Session.Dispose();

        using var second = new TestDesk(first.Data);
        await second.StartAsync();
        await TestDesk.Until(() => second.Main.Library.NoteText.Contains("Hades", StringComparison.Ordinal));

        var lines = second.Main.Library.NoteText.Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.Contains(second.Texts[TextKey.FieldStatus], lines[0]);
        Assert.Contains(second.Texts[TextKey.FieldReview], lines[1]);
        second.Main.Library.NoteCommand.Execute(null);
        Assert.Empty(new Outbox(first.Data.Folder, second.Log).Lost);
    }

    [AvaloniaTheory]
    [InlineData(Language.Portuguese)]
    [InlineData(Language.English)]
    public async Task What_needs_the_site_keeps_nothing_and_promises_nothing(Language language)
    {
        var (desk, edit) = await EditTests.OpenAsync(GameTab.Hours);
        using var _ = desk;
        Texts.Shared.Language = language;
        desk.Server.Changes.Before = Down;
        var file = desk.Data.Folder.FilePath("hours.csv");
        File.WriteAllText(file, "game,hours\nHades,1");
        desk.Desktop.File = file;

        edit.ChooseHoursFileCommand.Execute(null);
        await TestDesk.Until(() => desk.Server.Changes.Asked.Count > 0 && !desk.Session.Changes.IsBusy(1));
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.Empty(desk.Outbox.Changes);
        var said = desk.Main.Announcer.Text;
        Assert.DoesNotContain(desk.Texts[TextKey.ChangeKept], said);

        desk.Server.Site.Before = Down;
        await desk.Session.Library.RefreshAsync();
        await TestDesk.Until(() => !edit.CanReachSite);
        Assert.True(edit.CanChange);
        Texts.Shared.Language = Language.Portuguese;
    }
}
