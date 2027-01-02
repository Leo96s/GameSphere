using System.Text.Json.Nodes;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>What the person changes on the page of a game.</summary>
[Collection(nameof(TestDesk))]
public sealed class EditTests
{
    public EditTests() => Texts.Shared.Language = Language.Portuguese;

    private const string Unconfirmed = "Não conseguimos confirmar a mudança. Vê se ficou como querias.";

    private static Task Fail(ApiFailure failure, string? code = null) => Task.FromException(new ApiException(failure, code));

    // Holds the requests that start so, and lets the others pass.
    private static TaskCompletionSource Hold(TestDesk desk, string start)
    {
        var held = new TaskCompletionSource();
        desk.Server.Changes.Before = what => what.StartsWith(start, StringComparison.Ordinal) ? held.Task : Task.CompletedTask;
        return held;
    }

    private static int Asked(TestDesk desk, string start)
    {
        lock (desk.Server.Changes.Asked)
        {
            return desk.Server.Changes.Asked.Count(what => what.StartsWith(start, StringComparison.Ordinal));
        }
    }

    private static async Task GoToAsync(TestDesk desk, string title, GameTab tab)
    {
        desk.Main.Library.Close();
        desk.Main.Library.OpenCard(desk.Main.Library.Cards.Single(card => card.Title == title));
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);
        desk.Main.Library.Sheet.Tab = tab;
    }

    internal static async Task<(TestDesk Desk, GameEditViewModel Edit)> OpenAsync(GameTab tab)
    {
        var desk = await SiteScreens.SheetAsync("Hades", tab);
        return (desk, desk.Main.Library.Sheet.Edit);
    }

    [AvaloniaFact]
    public async Task The_status_is_saved_at_once_and_goes_back_when_it_fails()
    {
        var (desk, edit) = await OpenAsync(GameTab.Achievements);
        using var _ = desk;

        edit.Status = edit.Statuses.Single(status => status.Value == "Finished");
        // The end of the change, and not only that the site has it.
        await TestDesk.Until(() => desk.Main.Announcer.Text == "Estado guardado." && !desk.Session.Library.IsReading);
        Assert.Equal("Finished", edit.Status!.Value);
        Assert.Equal("2/5", desk.Main.Library.Sheet.Achievements);

        desk.Server.Changes.Before = _ => Task.FromException(new ApiException(ApiFailure.Rejected));
        edit.Status = edit.Statuses.Single(status => status.Value == "Paused");
        await TestDesk.Until(() => desk.Main.Announcer.Text == desk.Texts[TextKey.ChangeFailed]);
        Assert.Equal("Finished", edit.Status!.Value);

        // Without an answer it is kept, and stays on the screen.
        desk.Server.Changes.Before = _ => Task.FromException(new ApiException(ApiFailure.Server));
        edit.Status = edit.Statuses.Single(status => status.Value == "Paused");
        await TestDesk.Until(() => desk.Main.Announcer.Text == desk.Texts[TextKey.ChangeKept]);
        Assert.Equal("Paused", edit.Status!.Value);
    }

    [AvaloniaFact]
    public async Task A_failed_review_stays_and_a_reading_does_not_write_over_it()
    {
        var (desk, edit) = await OpenAsync(GameTab.Details);
        using var _ = desk;
        edit.Review = "Mine";
        desk.Server.Changes.Before = _ => Task.FromException(new ApiException(ApiFailure.Rejected));

        await edit.SaveReviewCommand.RunAsync();
        await desk.Session.Library.RefreshAsync();

        Assert.Equal("Mine", edit.Review);
        Assert.Equal(desk.Texts[TextKey.ChangeFailed], edit.ReviewError);
    }

    [AvaloniaFact]
    public async Task A_removed_game_never_comes_back_by_itself_until_the_person_adds_it_again()
    {
        var (desk, edit) = await OpenAsync(GameTab.Details);
        using var _ = desk;
        edit.RemoveCommand.Execute(null);

        await desk.Main.ConfirmDialogCommand.RunAsync();

        var kept = desk.Kept("Hades");
        Assert.Equal((LocalGameStatus.Skipped, true, (int?)null), (kept.Status, kept.IsRemoved, kept.GameId));
        Assert.Equal(LibraryPage.Cards, desk.Main.Library.Page);
        Assert.DoesNotContain(desk.Main.Library.Cards, card => card.Title == "Hades");
        Assert.Equal("Hades saiu da biblioteca.", desk.Main.Announcer.Text);
        desk.State.ForgetLibrary();
        desk.State.Merge([TestDesk.Game("Hades") with { Path = "/elsewhere" }]);
        Assert.True(desk.Kept("Hades").IsRemoved);
        Assert.Equal(LocalGameStatus.Skipped, desk.Kept("Hades").Status);
        desk.State.Save();
        Assert.True(new LocalState(desk.Data.Folder, desk.Log).Games.Single(game => game.Id == kept.Id).IsRemoved);

        await desk.Session.AskAgainAsync(kept.Id);
        Assert.False(desk.Kept("Hades").IsRemoved);
        Assert.NotEqual(LocalGameStatus.Skipped, desk.Kept("Hades").Status);
    }

    [AvaloniaFact]
    public async Task The_store_identity_is_enough_to_know_a_removed_game()
    {
        var found = TestDesk.Game("Alan Wake", store: GameStore.Epic) with { Heroic = new HeroicGame(HeroicRunner.Legendary, "abc") };
        using var desk = new TestDesk(isLinked: false).With(found);
        await desk.ImportAsync();
        await desk.Session.ForgetGameAsync(desk.Kept("Alan Wake").GameId!.Value);

        desk.State.Merge([found with { Title = "Another name", Path = "/elsewhere" }]);

        Assert.True(Assert.Single(desk.State.Games).IsRemoved);
    }

    [AvaloniaFact]
    public async Task A_save_is_sent_noted_as_sent_and_downloaded_away_from_the_game()
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        desk.Desktop.File = EditScreens.SaveFile(desk);

        await edit.SendSaveCommand.RunAsync();

        Assert.Equal("Save guardado. 1 conquista nova.", desk.Main.Announcer.Text);
        Assert.NotNull(desk.Kept("Hades").SaveHash);
        await TestDesk.Until(() => edit.Versions.Count == 2);

        desk.Desktop.Destination = Path.Combine(desk.Kept("Hades").Path, "copy.sav");
        await edit.Versions[0].DownloadCommand.RunAsync();
        Assert.True(edit.HasDownloadError);
        desk.Desktop.Destination = desk.Data.Folder.FilePath("copy.sav");
        await edit.DownloadAgainCommand.RunAsync();
        Assert.Equal(desk.Server.Changes.Content, File.ReadAllBytes(desk.Desktop.Destination));
        Assert.DoesNotContain(desk.Data.Files, file => file.EndsWith(".part", StringComparison.Ordinal));
    }

    [AvaloniaFact]
    public async Task A_save_that_arrived_without_an_answer_is_not_called_a_failure()
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        desk.Desktop.File = EditScreens.SaveFile(desk);
        desk.Server.Changes.Before = what =>
        {
            if (!what.StartsWith("send", StringComparison.Ordinal))
            {
                return Task.CompletedTask;
            }

            desk.Server.Site.Saves.Add(new ServerSave(2, "slot.sav", 6, DateTimeOffset.UnixEpoch, 50));
            return Task.FromException(new ApiException(ApiFailure.Offline));
        };

        await edit.SendSaveCommand.RunAsync();

        Assert.False(edit.HasSendError);
        Assert.Equal("Save guardado.", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task A_long_upload_of_one_game_leaves_the_others_free_and_shows_again()
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        var held = Hold(desk, "send 1 ");
        desk.Desktop.File = EditScreens.SaveFile(desk);
        var first = edit.SendSaveCommand.RunAsync();
        await TestDesk.Until(() => Asked(desk, "send 1 ") == 1);

        await GoToAsync(desk, "Dave the Diver", GameTab.Saves);
        Assert.False(edit.IsSending);
        await edit.SendSaveCommand.RunAsync();

        Assert.Equal(1, Asked(desk, "send 2 "));
        await GoToAsync(desk, "Hades", GameTab.Saves);
        Assert.True(edit.IsSending);
        held.SetResult();
        await first;
        Assert.False(edit.IsSending);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_review_or_hours_that_fail_after_the_page_was_left_are_told_and_put_back(bool isHours)
    {
        var (desk, edit) = await OpenAsync(isHours ? GameTab.Hours : GameTab.Details);
        using var _ = desk;
        var held = Hold(desk, isHours ? "hours" : "review");
        (edit.Review, edit.Hours, edit.Minutes) = ("Mine", "12", "7");
        var saving = (isHours ? edit.SaveHoursCommand : edit.SaveReviewCommand).RunAsync();
        await TestDesk.Until(() => Asked(desk, isHours ? "hours" : "review") == 1);
        await GoToAsync(desk, "Dave the Diver", GameTab.Details);

        held.SetException(new ApiException(ApiFailure.Rejected));
        await saving;

        Assert.False(edit.HasReviewError || edit.HasHoursError);
        Assert.StartsWith("Hades: ", desk.Main.Announcer.Text);
        await GoToAsync(desk, "Hades", GameTab.Details);
        Assert.True(isHours ? edit.HasHoursError : edit.HasReviewError);
        Assert.Equal(isHours ? "12 7" : "Mine", isHours ? $"{edit.Hours} {edit.Minutes}" : edit.Review);

        await desk.Session.UnlinkAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        Assert.False(edit.HasReviewError || edit.HasHoursError);
    }

    [AvaloniaFact]
    public async Task A_change_refused_because_another_runs_is_said()
    {
        using var shown = await ShownWindow.OpenAsync("edit, no cover");
        var desk = shown.Desk;
        var edit = desk.Main.Library.Sheet.Edit;
        var held = Hold(desk, "colour");
        edit.Colours.Single(colour => colour.Choice.Value == "Orange").Choice.IsChosen = true;
        await TestDesk.Until(() => Asked(desk, "colour") == 1);
        var list = Assert.Single(shown.Visible<ComboBox>(), found => ShownWindow.NameOf(found) == "Estado");
        var before = list.SelectedItem;

        list.SelectedItem = edit.Statuses.Single(status => status.Value == "Paused");
        shown.Settle();

        Assert.Equal(desk.Texts[TextKey.ChangeBusy], desk.Main.Announcer.Text);
        Assert.Same(before, list.SelectedItem);
        desk.Main.Announcer.Say("");
        await edit.SaveReviewCommand.RunAsync();
        Assert.Equal(desk.Texts[TextKey.ChangeBusy], desk.Main.Announcer.Text);
        Assert.True(edit.SaveReviewCommand.CanExecute(null));
        held.SetResult();
    }

    [AvaloniaFact]
    public async Task The_last_colour_chosen_wins()
    {
        var (desk, edit) = await OpenAsync(GameTab.Details);
        using var _ = desk;
        var held = Hold(desk, "colour 1 Orange");
        edit.Colours.Single(colour => colour.Choice.Value == "Orange").Choice.IsChosen = true;
        await TestDesk.Until(() => Asked(desk, "colour") == 1);

        edit.Colours.Single(colour => colour.Choice.Value == "Pink").Choice.IsChosen = true;
        held.SetResult();
        await TestDesk.Until(() => desk.Server.Site.Games[0].CardColor == SiteCardColor.Pink);
        await TestDesk.Until(() => !desk.Session.Changes.IsBusy(1) && !desk.Session.Library.IsReading);

        Assert.True(edit.Colours.Single(colour => colour.Choice.Value == "Pink").Choice.IsChosen);
    }

    [AvaloniaTheory]
    [InlineData("gone")]
    [InlineData("there")]
    [InlineData("unreadable")]
    public async Task A_removal_with_an_uncertain_answer_reads_the_game_before_saying_what_happened(string found)
    {
        var (desk, edit) = await OpenAsync(GameTab.Details);
        using var _ = desk;
        desk.Server.Changes.Before = what =>
            what.StartsWith("remove", StringComparison.Ordinal) ? Fail(ApiFailure.Server)
            : !what.StartsWith("saves", StringComparison.Ordinal) || found == "there" ? Task.CompletedTask
            : found == "gone" ? Fail(ApiFailure.Rejected, "game_not_found")
            : Fail(ApiFailure.Offline);
        edit.RemoveCommand.Execute(null);

        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.Equal(found == "gone", desk.Kept("Hades").IsRemoved);
        Assert.Equal(
            found switch
            {
                "gone" => null,
                "there" => "O site não respondeu. Nada foi apagado.",
                _ => "Não conseguimos confirmar se o jogo foi apagado. Vê na tua biblioteca.",
            },
            desk.Main.Dialog?.Error);
    }

    [AvaloniaFact]
    public async Task A_removal_that_is_limited_says_to_wait()
    {
        var (desk, edit) = await OpenAsync(GameTab.Details);
        using var _ = desk;
        desk.Server.Changes.Before = _ => Fail(ApiFailure.Limited);
        edit.RemoveCommand.Execute(null);

        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.Equal(desk.Texts[TextKey.TooManyBody], desk.Main.Dialog?.Error);
    }

    [AvaloniaFact]
    public async Task A_removal_answered_when_the_link_has_ended_is_still_marked()
    {
        var (desk, edit) = await OpenAsync(GameTab.Details);
        using var _ = desk;
        var held = Hold(desk, "remove");
        edit.RemoveCommand.Execute(null);
        var removing = desk.Main.ConfirmDialogCommand.RunAsync();
        await TestDesk.Until(() => Asked(desk, "remove") == 1);

        await desk.Session.UnlinkAsync();
        var said = desk.Main.Announcer.Text;
        held.SetResult();
        await removing;

        Assert.True(desk.Kept("Hades").IsRemoved);
        Assert.Equal(said, desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task An_upload_that_cannot_be_confirmed_is_looked_for_before_it_is_sent_again()
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        desk.Desktop.File = EditScreens.SaveFile(desk);
        var isDown = false;
        desk.Server.Changes.Before = what =>
        {
            if (what.StartsWith("send", StringComparison.Ordinal))
            {
                desk.Server.Site.Saves.Insert(0, new ServerSave(2, "slot.sav", 6, DateTimeOffset.UnixEpoch, 50));
                isDown = true;
            }

            return isDown ? Fail(ApiFailure.Server) : Task.CompletedTask;
        };

        await edit.SendSaveCommand.RunAsync();

        Assert.Equal("Não conseguimos confirmar se o save chegou. Ao tentar de novo, vemos primeiro se já lá está.", edit.SendError);
        Assert.Null(desk.Kept("Hades").SaveHash);
        await edit.RetrySendCommand.RunAsync();
        Assert.Equal(1, Asked(desk, "send"));

        desk.Server.Changes.Before = _ => Task.CompletedTask;
        await edit.RetrySendCommand.RunAsync();
        Assert.Equal(1, Asked(desk, "send"));
        Assert.False(edit.HasSendError);
        Assert.NotNull(desk.Kept("Hades").SaveHash);
    }

    [AvaloniaFact]
    public async Task A_version_that_the_page_did_not_have_is_not_taken_for_the_one_sent()
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        desk.Desktop.File = EditScreens.SaveFile(desk);
        desk.Server.Site.Saves.Insert(0, new ServerSave(2, "slot.sav", 6, DateTimeOffset.UnixEpoch, 50));
        desk.Server.Changes.Before = what =>
            what.StartsWith("send", StringComparison.Ordinal) ? Fail(ApiFailure.Server) : Task.CompletedTask;

        await edit.SendSaveCommand.RunAsync();

        Assert.Equal(desk.Texts[TextKey.SendSaveFailed], edit.SendError);
        Assert.Null(desk.Kept("Hades").SaveHash);
    }

    [AvaloniaFact]
    public async Task An_hours_file_that_cannot_be_checked_is_not_called_a_failure()
    {
        var (desk, edit) = await OpenAsync(GameTab.Hours);
        using var _ = desk;
        desk.Desktop.File = desk.Data.Folder.FilePath("hours.csv");
        File.WriteAllBytes(desk.Desktop.File, [1]);
        desk.Server.Changes.Before = _ =>
        {
            desk.Server.Site.Before = _ => Fail(ApiFailure.Offline);
            return Fail(ApiFailure.Offline);
        };

        await edit.ChooseHoursFileCommand.RunAsync();

        Assert.Equal("Não conseguimos confirmar se as horas do ficheiro chegaram. Vê as horas do jogo.", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task The_used_space_does_not_pass_to_who_comes_next()
    {
        var desk = await SiteScreens.SheetAsync("Hades", GameTab.Saves, found =>
            found.Server.Changes.Storage = new SiteStorage(10, 10, []));
        using var _ = desk;
        var edit = desk.Main.Library.Sheet.Edit;
        await TestDesk.Until(() => edit.IsFull);

        await desk.Session.UnlinkAsync();
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();

        Assert.False(edit.IsFull);
        Assert.False(edit.HasStorage);
    }

    [AvaloniaFact]
    public async Task A_download_is_checked_again_before_it_is_written()
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        using var folders = new TemporaryData();
        var away = Directory.CreateDirectory(folders.Folder.FilePath("downloads")).FullName;
        var saves = Path.GetDirectoryName(desk.Kept("Hades").SaveChoice!.Path!)!;
        desk.Desktop.Destination = Path.Combine(away, "copy.sav");
        var held = Hold(desk, "content");
        var download = edit.Versions[0].DownloadCommand.RunAsync();
        await TestDesk.Until(() => Asked(desk, "content") == 1);

        Directory.Delete(away);
        Directory.CreateSymbolicLink(away, saves);
        held.SetResult();
        await download;

        Assert.True(edit.HasDownloadError);
        Assert.False(File.Exists(Path.Combine(saves, "copy.sav")));
    }

    [AvaloniaFact]
    public async Task The_folder_of_an_entry_still_without_a_game_of_the_same_title_is_protected()
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        using var folders = new TemporaryData();
        var other = Directory.CreateDirectory(folders.Folder.FilePath("other")).FullName;
        // The library has it under another title, and a second copy that waits is found with that one.
        desk.Server.Site.Games[0] = desk.Server.Site.Games[0] with { Title = "Farol de Hades" };
        await desk.Session.Library.RefreshAsync();
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);
        desk.State.Merge([TestDesk.Game("FAROL DE HADES", store: GameStore.Gog) with { Path = other }]);
        Assert.Null(desk.State.Games.Single(game => game.Path == other).GameId);
        desk.Desktop.Destination = Path.Combine(other, "copy.sav");

        await edit.Versions[0].DownloadCommand.RunAsync();

        Assert.True(edit.HasDownloadError);
    }

    [AvaloniaFact]
    public async Task A_file_sent_by_hand_is_explained_without_promising_to_send_it_later()
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        desk.Desktop.File = desk.Data.Folder.FilePath("empty.sav");
        File.WriteAllBytes(desk.Desktop.File, []);
        await edit.SendSaveCommand.RunAsync();
        Assert.Equal("O ficheiro está vazio. Escolhe outro.", edit.SendError);

        desk.Server.Changes.Before = what =>
            what.StartsWith("send", StringComparison.Ordinal) ? Fail(ApiFailure.Rejected, "storage_full") : Task.CompletedTask;
        desk.Desktop.File = EditScreens.SaveFile(desk);
        await edit.SendSaveCommand.RunAsync();
        Assert.Equal(desk.Texts[TextKey.SpaceFull], edit.SendError);
        Assert.DoesNotContain("no site", desk.Texts[TextKey.HoursHint]);
        Assert.DoesNotContain("exemplo", desk.Texts[TextKey.HoursFileInvalid]);
    }

    [AvaloniaTheory]
    [InlineData("title")]
    [InlineData("steam")]
    [InlineData("heroic")]
    public async Task What_still_waits_of_a_removed_game_is_marked_too(string same)
    {
        using var data = new TemporaryData();
        var found = new LocalState(data.Folder, new MemoryLog());
        found.Merge(
        [
            TestDesk.Game("Hades") with { SteamAppId = 10, Heroic = new HeroicGame(HeroicRunner.Legendary, "abc") },
            TestDesk.Game("Another") with { Path = "/pc/disk/another" },
        ]);
        found.Save();
        // Two entries of one game, which a search by itself would have joined.
        var path = data.Folder.FilePath("state.json");
        var saved = JsonNode.Parse(File.ReadAllText(path))!;
        var (added, waiting) = (saved["games"]![0]!, saved["games"]![1]!);
        (added["status"], added["gameId"]) = ("inLibrary", 7);
        if (same == "title")
        {
            waiting["title"] = "HADES";
        }
        else
        {
            var field = same == "steam" ? "steamAppId" : "heroic";
            waiting[field] = added[field]!.DeepClone();
        }

        File.WriteAllText(path, saved.ToJsonString());
        using var desk = new TestDesk(data);

        await desk.Session.ForgetGameAsync(7);

        Assert.All(desk.State.Games, game => Assert.Equal((true, LocalGameStatus.Skipped), (game.IsRemoved, game.Status)));
        Assert.Equal(2, desk.State.Games.Count);
    }
}
