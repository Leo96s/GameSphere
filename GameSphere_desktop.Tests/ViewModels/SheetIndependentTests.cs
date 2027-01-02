using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Cases of the game page taken from the contract (A2 to A8).</summary>
[Collection(nameof(TestDesk))]
public sealed class SheetIndependentTests
{
    public SheetIndependentTests() => Texts.Shared.Language = Language.Portuguese;

    private static async Task<(TestDesk Desk, GameEditViewModel Edit)> OpenAsync(GameTab tab)
    {
        var desk = await SiteScreens.SheetAsync("Hades", tab);
        return (desk, desk.Main.Library.Sheet.Edit);
    }

    private static Task Fail(ApiFailure failure, string? code = null) =>
        Task.FromException(new ApiException(failure, code));

    private static Task Idle(TestDesk desk) =>
        TestDesk.Until(() => !desk.Session.Library.IsReading && !desk.Session.Library.IsReadingGame);

    private static string FileWith(TestDesk desk, string name, byte[] content)
    {
        var path = desk.Data.Folder.FilePath(name);
        File.WriteAllBytes(path, content);
        return path;
    }

    private static string Sparse(TestDesk desk, string name, long length, params byte[] start)
    {
        var path = FileWith(desk, name, start);
        using var file = File.OpenWrite(path);
        file.SetLength(length);
        return path;
    }

    private static int Asked(TestDesk desk, string start) =>
        desk.Server.Changes.Asked.Count(what => what.StartsWith(start, StringComparison.Ordinal));

    // A2: the state of the page.

    [AvaloniaFact]
    public async Task No_connection_disables_the_changes()
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        desk.Server.Site.Before = _ => Fail(ApiFailure.Offline);
        await desk.Session.Library.RefreshAsync();
        desk.Desktop.File = FileWith(desk, "slot.sav", [1, 2]);

        await edit.SendSaveCommand.RunAsync();
        edit.RemoveCommand.Execute(null);
        edit.Versions[0].DeleteCommand.Execute(null);

        // The view disables with this what only the site does. The status, the review and the hours are kept.
        Assert.False(edit.CanReachSite);
        Assert.True(edit.CanChange);
        Assert.False(edit.CanSend);
        Assert.False(desk.Main.Library.CanAddGame);
        Assert.False(desk.Main.HasDialog);
        Assert.Empty(desk.Server.Changes.Asked.Where(what => what != "storage"));
    }

    [AvaloniaFact]
    public async Task An_old_reading_that_arrives_after_a_change_does_not_undo_it()
    {
        var (desk, edit) = await OpenAsync(GameTab.Achievements);
        using var _ = desk;
        await Idle(desk);
        var old = new TaskCompletionSource();
        var isHeld = false;
        desk.Server.Site.Before = what =>
        {
            if (what != "medals" || isHeld)
            {
                return Task.CompletedTask;
            }

            isHeld = true;
            return old.Task;
        };
        var reading = desk.Session.Library.RefreshAsync();
        await TestDesk.Until(() => isHeld);

        edit.Status = edit.Statuses.Single(status => status.Value == "Finished");
        await TestDesk.Until(() => desk.Main.Announcer.Text == "Estado guardado.");
        old.SetResult();
        await reading;
        await Idle(desk);

        Assert.Equal("Finished", edit.Status!.Value);
        Assert.Equal(SiteGameStatus.Finished, desk.Session.Library.Library!.Games.Single(game => game.Id == 1).Status);
    }

    [AvaloniaFact]
    public async Task The_status_list_shows_what_was_saved_after_two_quick_changes()
    {
        using var shown = await ShownWindow.OpenAsync("edit, no cover");
        var desk = shown.Desk;
        var edit = desk.Main.Library.Sheet.Edit;
        var held = new TaskCompletionSource();
        desk.Server.Changes.Before = _ => held.Task;
        var list = Assert.Single(shown.Visible<ComboBox>(), found => ShownWindow.NameOf(found) == "Estado");

        list.SelectedItem = edit.Statuses.Single(status => status.Value == "Finished");
        shown.Settle();
        list.SelectedItem = edit.Statuses.Single(status => status.Value == "Paused");
        shown.Settle();
        held.SetResult();
        await TestDesk.Until(() => desk.Main.Announcer.Text == "Estado guardado.");
        await Idle(desk);
        shown.Settle();

        var saved = desk.Server.Site.Games.Single(game => game.Id == 1).Status.ToString();
        Assert.Equal(saved, ((FilterOption)list.SelectedItem!).Value);
    }

    [AvaloniaFact]
    public async Task An_account_unlinked_in_the_middle_of_a_change_drops_the_answer()
    {
        var (desk, edit) = await OpenAsync(GameTab.Achievements);
        using var _ = desk;
        var held = new TaskCompletionSource();
        desk.Server.Changes.Before = _ => held.Task;
        edit.Status = edit.Statuses.Single(status => status.Value == "Finished");
        await TestDesk.Until(() => Asked(desk, "status") == 1);

        await desk.Session.UnlinkAsync();
        var said = desk.Main.Announcer.Text;
        held.SetResult();
        for (var i = 0; i < 20; i++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal(said, desk.Main.Announcer.Text);
        Assert.Null(desk.Session.Library.Library);
    }

    [AvaloniaFact]
    public async Task A_reading_does_not_write_over_hours_and_a_review_being_typed()
    {
        var (desk, edit) = await OpenAsync(GameTab.Hours);
        using var _ = desk;
        (edit.Hours, edit.Minutes, edit.Review) = ("12", "7", "Half written");

        await desk.Session.Library.RefreshAsync();
        await Idle(desk);

        Assert.Equal(("12", "7", "Half written"), (edit.Hours, edit.Minutes, edit.Review));
    }

    // A7: hours.

    [AvaloniaTheory]
    [InlineData("100000", "0", 6_000_000)]
    [InlineData("0", "0", 0)]
    [InlineData("", "59", 59)]
    [InlineData("100000", "1", -1)]
    [InlineData("100001", "", -1)]
    [InlineData("1", "60", -1)]
    [InlineData("-1", "0", -1)]
    [InlineData("", "", -1)]
    public async Task Typed_hours_have_limits(string hours, string minutes, int total)
    {
        var (desk, edit) = await OpenAsync(GameTab.Hours);
        using var _ = desk;
        (edit.Hours, edit.Minutes) = (hours, minutes);

        await edit.SaveHoursCommand.RunAsync();

        Assert.Equal(total < 0, edit.HasHoursError);
        Assert.Equal(total < 0 ? 0 : 1, Asked(desk, "hours"));
        if (total >= 0)
        {
            Assert.Contains($"hours 1 {total}", desk.Server.Changes.Asked);
        }
    }

    [AvaloniaFact]
    public async Task The_chosen_hours_source_counts_and_a_failure_puts_the_other_back()
    {
        var (desk, edit) = await OpenAsync(GameTab.Hours);
        using var _ = desk;
        desk.Server.Changes.Before = _ => Fail(ApiFailure.Rejected);
        var manual = edit.Sources.Single(source => source.Source == SitePlayTimeSource.Manual);
        var pc = edit.Sources.Single(source => source.Source == SitePlayTimeSource.Pc);

        (pc.IsChosen, manual.IsChosen) = (false, true);
        await TestDesk.Until(() => desk.Main.Announcer.Text == "O site não respondeu e nada mudou.");

        Assert.True(pc.IsChosen);
        Assert.False(manual.IsChosen);

        desk.Server.Changes.Before = _ => Task.CompletedTask;
        (pc.IsChosen, manual.IsChosen) = (false, true);
        await TestDesk.Until(() => edit.Sources.Single(source => source.Source == SitePlayTimeSource.Manual).Counts);
        await Idle(desk);

        Assert.True(manual.IsChosen);
        Assert.Contains("source 1 Manual", desk.Server.Changes.Asked);
    }

    [AvaloniaTheory]
    [InlineData("hours.txt", 10, false)]
    [InlineData("hours.csv", (256 * 1024) + 1, false)]
    [InlineData("hours.CSV", 256 * 1024, true)]
    [InlineData("hours.json", 10, true)]
    public async Task The_hours_file_is_checked_before_it_is_sent(string name, int size, bool isSent)
    {
        var (desk, edit) = await OpenAsync(GameTab.Hours);
        using var _ = desk;
        desk.Desktop.File = FileWith(desk, name, new byte[size]);

        await edit.ChooseHoursFileCommand.RunAsync();

        Assert.Equal(isSent ? 1 : 0, Asked(desk, "import"));
        Assert.NotNull(desk.Main.Announcer.Text);
    }

    [AvaloniaTheory]
    [InlineData("hours_file_too_large", "O ficheiro de horas tem mais de 256 KB.")]
    [InlineData("hours_file_invalid", null)]
    [InlineData("hours_game_not_found", null)]
    [InlineData("hours_file_type", null)]
    public async Task A_refused_hours_file_says_why(string code, string? text)
    {
        var (desk, edit) = await OpenAsync(GameTab.Hours);
        using var _ = desk;
        desk.Server.Changes.Before = _ => Fail(ApiFailure.Rejected, code);
        desk.Desktop.File = FileWith(desk, "hours.csv", [1]);

        await edit.ChooseHoursFileCommand.RunAsync();

        Assert.NotNull(desk.Main.Announcer.Text);
        Assert.NotEqual("O site não respondeu e nada mudou.", desk.Main.Announcer.Text);
        Assert.Equal(text ?? desk.Main.Announcer.Text, desk.Main.Announcer.Text);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_hours_file_with_an_uncertain_answer_is_looked_for_before_calling_it_failed(bool isReadingAlready)
    {
        var (desk, edit) = await OpenAsync(GameTab.Hours);
        using var _ = desk;
        await Idle(desk);
        var old = new TaskCompletionSource();
        var isHeld = false;
        Task reading = Task.CompletedTask;
        if (isReadingAlready)
        {
            desk.Server.Site.Before = what =>
            {
                if (what != "medals" || isHeld)
                {
                    return Task.CompletedTask;
                }

                isHeld = true;
                return old.Task;
            };
            reading = desk.Session.Library.RefreshAsync();
            await TestDesk.Until(() => isHeld);
        }

        var isSent = false;
        desk.Server.Changes.Before = _ =>
        {
            var game = desk.Server.Site.Games[0];
            desk.Server.Site.Games[0] = game with
            {
                PlayTime = game.PlayTime with
                {
                    Sources = [.. game.PlayTime.Sources, new SitePlayTimeRecord(SitePlayTimeSource.File, 2700, DateTimeOffset.UnixEpoch)],
                },
            };
            isSent = true;
            return Fail(ApiFailure.Offline);
        };
        desk.Desktop.File = FileWith(desk, "hours.csv", [1]);

        var import = edit.ChooseHoursFileCommand.RunAsync();
        await TestDesk.Until(() => isSent);
        for (var i = 0; i < 10; i++)
        {
            await Task.Delay(5, TestContext.Current.CancellationToken);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        }

        old.TrySetResult();
        await reading;
        await import;

        Assert.StartsWith("Horas lidas do ficheiro", desk.Main.Announcer.Text);
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_steam_game_is_asked_about_only_when_there_are_hours_from_steam(bool hasSteamHours)
    {
        var (desk, edit) = await OpenAsync(GameTab.Hours);
        using var _ = desk;
        if (hasSteamHours)
        {
            var game = desk.Server.Site.Games[0];
            desk.Server.Site.Games[0] = game with
            {
                PlayTime = game.PlayTime with
                {
                    Sources = [.. game.PlayTime.Sources, new SitePlayTimeRecord(SitePlayTimeSource.Steam, 60, DateTimeOffset.UnixEpoch)],
                },
            };
            await desk.Session.Library.RefreshAsync();
            await Idle(desk);
        }

        edit.ChooseSteamGameCommand.Execute(null);
        await TestDesk.Until(() => !desk.Main.SteamGames.IsLoading);
        // Those already in the library of the site can be chosen too.
        Assert.Equal(4, desk.Main.SteamGames.Rows.Count);
        await desk.Main.SteamGames.Rows[0].UseCommand.RunAsync();

        Assert.Equal(hasSteamHours, desk.Main.HasDialog);
        Assert.Equal(hasSteamHours ? 0 : 1, Asked(desk, "steam game 1 "));
    }

    // A5: picture and review.

    [AvaloniaTheory]
    [InlineData("gif", 20, false)]
    [InlineData("png", (5 * 1024 * 1024) + 1, false)]
    [InlineData("png", 5 * 1024 * 1024, true)]
    [InlineData("jpg", 20, true)]
    [InlineData("webp", 20, true)]
    [InlineData("empty", 0, false)]
    public async Task The_picture_is_checked_before_it_is_sent(string kind, int size, bool isSent)
    {
        var (desk, edit) = await OpenAsync(GameTab.Details);
        using var _ = desk;
        byte[] start = kind switch
        {
            "gif" => "GIF89a"u8.ToArray(),
            "png" => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A],
            "jpg" => [0xFF, 0xD8, 0xFF, 0xE0],
            "webp" => "RIFF0000WEBPVP8 "u8.ToArray(),
            _ => [],
        };
        desk.Desktop.File = Sparse(desk, "cover.bin", size, start);

        await edit.ChoosePictureCommand.RunAsync();

        Assert.Equal(isSent ? 1 : 0, Asked(desk, "cover"));
        Assert.Equal(!isSent, edit.HasPictureError);
    }

    [AvaloniaFact]
    public async Task A_picture_that_does_not_fit_in_the_quota_says_so()
    {
        var (desk, edit) = await OpenAsync(GameTab.Details);
        using var _ = desk;
        desk.Server.Changes.Before = _ => Fail(ApiFailure.Rejected, "storage_full");
        desk.Desktop.File = FileWith(desk, "cover.png", [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);

        await edit.ChoosePictureCommand.RunAsync();

        Assert.NotNull(edit.PictureError);
        Assert.NotEqual("O site não respondeu e nada mudou.", edit.PictureError);
    }

    [AvaloniaFact]
    public async Task A_review_is_deleted_only_after_the_question_and_needs_a_score()
    {
        var (desk, edit) = await OpenAsync(GameTab.Details);
        using var _ = desk;

        edit.DeleteReviewCommand.Execute(null);

        Assert.True(desk.Main.HasDialog);
        Assert.Equal(0, Asked(desk, "delete review"));
        await desk.Main.ConfirmDialogCommand.RunAsync();
        await Idle(desk);
        Assert.Equal((false, ""), (edit.HasReview, edit.Review));

        await edit.SaveReviewCommand.RunAsync();
        Assert.True(edit.HasReviewError);
        Assert.Equal(0, Asked(desk, "review"));
    }

    // A8: saves.

    [AvaloniaFact]
    public async Task A_save_over_50_MB_is_not_sent()
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        desk.Desktop.File = Sparse(desk, "big.sav", (50L * 1024 * 1024) + 1, 1);

        await edit.SendSaveCommand.RunAsync();

        Assert.Equal(0, Asked(desk, "send"));
        Assert.True(edit.HasSendError);
        Assert.False(edit.CanRetrySend);
    }

    [AvaloniaFact]
    public async Task A_full_quota_stops_sending_until_a_version_is_deleted()
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        desk.Server.Changes.Before = what =>
            what.StartsWith("send", StringComparison.Ordinal) ? Fail(ApiFailure.Rejected, "storage_full") : Task.CompletedTask;
        desk.Desktop.File = FileWith(desk, "slot.sav", [5, 5]);

        await edit.SendSaveCommand.RunAsync();

        Assert.True(edit.IsFull);
        Assert.False(edit.CanSend);
        edit.Versions[0].DeleteCommand.Execute(null);
        await desk.Main.ConfirmDialogCommand.RunAsync();
        await TestDesk.Until(() => edit.CanSend);
        await Idle(desk);
        Assert.Empty(edit.Versions);
        Assert.True(desk.Main.Library.Sheet.HasNoVersions);
    }

    [AvaloniaFact]
    public async Task What_was_sent_by_hand_is_not_queued_again_and_another_content_is()
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        var id = desk.Kept("Hades").Id;
        desk.Outbox.QueueSave(id, "slot.sav", [1, 2, 3], desk.Clock.GetUtcNow(), null, null);
        desk.Desktop.File = FileWith(desk, "slot.sav", [1, 2, 3]);

        await edit.SendSaveCommand.RunAsync();

        Assert.Empty(desk.Outbox.Saves.Where(save => save.Game == id));
        desk.Outbox.QueueSave(id, "slot.sav", [1, 2, 3], desk.Clock.GetUtcNow(), null, desk.Kept("Hades").SaveHash);
        Assert.Empty(desk.Outbox.Saves.Where(save => save.Game == id));
        desk.Outbox.QueueSave(id, "slot.sav", [4], desk.Clock.GetUtcNow(), null, desk.Kept("Hades").SaveHash);
        Assert.Single(desk.Outbox.Saves, save => save.Game == id);
    }

    [AvaloniaTheory]
    [InlineData("followed")]
    [InlineData("save folder")]
    [InlineData("below the save folder")]
    [InlineData("link to the followed save")]
    [InlineData("link to the save folder")]
    [InlineData("game folder")]
    [InlineData("link to the game folder")]
    public async Task A_download_never_goes_over_the_save_or_into_the_folders_of_the_game(string where)
    {
        using var folders = new TemporaryData();
        var game = Directory.CreateDirectory(folders.Folder.FilePath("installed")).FullName;
        using var desk = await BackgroundScene.OpenAsync(
            Texts.Shared, games => [.. games.Select(found => found.Title == "Hades" ? found with { Path = game } : found)]);
        await Idle(desk);
        await desk.Session.Library.RefreshAsync();
        desk.Main.Library.OpenCard(desk.Main.Library.Cards.Single(card => card.Title == "Hades"));
        await Idle(desk);
        desk.Main.Library.Sheet.Tab = GameTab.Saves;
        var edit = desk.Main.Library.Sheet.Edit;
        var followed = desk.Kept("Hades").SaveChoice!.Path!;
        var folder = Path.GetDirectoryName(followed)!;
        var link = desk.Data.Folder.FilePath("link");
        var destination = where switch
        {
            "followed" => followed,
            "save folder" => Path.Combine(folder, "copy.sav"),
            "below the save folder" => Path.Combine(Directory.CreateDirectory(Path.Combine(folder, "sub")).FullName, "copy.sav"),
            "link to the followed save" => File.CreateSymbolicLink(link, followed).FullName,
            "link to the save folder" => Path.Combine(Directory.CreateSymbolicLink(link, folder).FullName, "copy.sav"),
            "game folder" => Path.Combine(game, "copy.sav"),
            _ => Path.Combine(Directory.CreateSymbolicLink(link, game).FullName, "copy.sav"),
        };
        var before = File.ReadAllBytes(followed);
        desk.Desktop.Destination = destination;

        await edit.Versions[0].DownloadCommand.RunAsync();

        Assert.True(edit.HasDownloadError);
        Assert.True(edit.CanDownloadAgain);
        Assert.Equal(0, Asked(desk, "content"));
        Assert.Equal(before, File.ReadAllBytes(followed));
    }

    [AvaloniaTheory]
    [InlineData("site")]
    [InlineData("disk")]
    public async Task A_download_that_fails_leaves_what_was_there_and_no_other_file(string failing)
    {
        var (desk, edit) = await OpenAsync(GameTab.Saves);
        using var _ = desk;
        var folder = Directory.CreateDirectory(desk.Data.Folder.FilePath("downloads")).FullName;
        var destination = Path.Combine(folder, "kept.sav");
        File.WriteAllBytes(destination, [42]);
        if (failing == "site")
        {
            desk.Server.Changes.Before = what =>
                what.StartsWith("content", StringComparison.Ordinal) ? Fail(ApiFailure.Server) : Task.CompletedTask;
        }
        else
        {
            // The move cannot take the place of a folder.
            File.Delete(destination);
            Directory.CreateDirectory(destination);
            File.WriteAllBytes(Path.Combine(destination, "inside"), [42]);
        }

        desk.Desktop.Destination = destination;

        await edit.Versions[0].DownloadCommand.RunAsync();

        Assert.Equal([42], File.ReadAllBytes(failing == "site" ? destination : Path.Combine(destination, "inside")));
        Assert.Single(Directory.GetFileSystemEntries(folder));
    }

    // A6: removed games do not come back.

    [AvaloniaFact]
    public async Task A_removed_game_stays_removed_after_another_link_and_a_restart()
    {
        using var data = new TemporaryData();
        using var desk = new TestDesk(data, isLinked: false).With(TestDesk.Game("Hades"));
        await desk.ImportAsync();
        await desk.Session.ForgetGameAsync(desk.Kept("Hades").GameId!.Value);
        var sent = desk.Library.SentTitles(FakeLibrary.Import).Count;

        await desk.Session.UnlinkAsync();
        desk.Server.HasKey = false;
        await desk.Link.LinkCommand.RunAsync();
        var searches = desk.Finder.Calls.Count;
        desk.Link.FindGamesCommand.Execute(null);
        await TestDesk.Until(() => desk.Finder.Calls.Count > searches && desk.Session.Work == SessionWork.None);

        Assert.Equal(sent, desk.Library.SentTitles(FakeLibrary.Import).Count);
        Assert.Equal((true, LocalGameStatus.Skipped), (desk.Kept("Hades").IsRemoved, desk.Kept("Hades").Status));
        var again = new LocalState(data.Folder, new MemoryLog());
        again.Merge([TestDesk.Game("Hades", store: GameStore.Epic) with { Path = "/another/place" }]);
        Assert.Equal((true, LocalGameStatus.Skipped), (Assert.Single(again.Games).IsRemoved, again.Games[0].Status));
    }

    [AvaloniaFact]
    public async Task A_removed_game_found_with_another_path_title_and_the_same_steam_id_stays_removed()
    {
        using var desk = new TestDesk(isLinked: false).With(TestDesk.Game("Hades") with { SteamAppId = 10 });
        await desk.ImportAsync();
        await desk.Session.ForgetGameAsync(desk.Kept("Hades").GameId!.Value);

        desk.State.Merge([TestDesk.Game("Hades GOTY") with { SteamAppId = 10, Path = "/elsewhere" }]);

        var kept = Assert.Single(desk.State.Games);
        Assert.Equal((true, LocalGameStatus.Skipped), (kept.IsRemoved, kept.Status));
    }

    [AvaloniaFact]
    public async Task A_game_removed_while_not_installed_is_not_added_by_a_later_search()
    {
        var desk = await SiteScreens.SheetAsync(SiteScreens.Away, GameTab.Details);
        using var _ = desk;
        desk.Main.Library.Sheet.Edit.RemoveCommand.Execute(null);
        await desk.Main.ConfirmDialogCommand.RunAsync();

        // It is installed afterwards, and a search finds it.
        desk.State.Merge([TestDesk.Game(SiteScreens.Away)]);

        Assert.DoesNotContain(desk.State.Games, game => game.Title == SiteScreens.Away && game.Status == LocalGameStatus.Waiting);
    }

    [AvaloniaFact]
    public async Task A_state_file_without_the_mark_loads_as_before()
    {
        using var data = new TemporaryData();
        var state = new LocalState(data.Folder, new MemoryLog());
        state.Merge([TestDesk.Game("Hades")]);
        state.Save();
        var path = data.Folder.FilePath("state.json");
        var json = System.Text.Json.Nodes.JsonNode.Parse(await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken))!;
        Assert.True(json["games"]![0]!.AsObject().Remove("isRemoved"));
        await File.WriteAllTextAsync(path, json.ToJsonString(), TestContext.Current.CancellationToken);

        var game = Assert.Single(new LocalState(data.Folder, new MemoryLog()).Games);

        Assert.Equal(("Hades", false, LocalGameStatus.Waiting), (game.Title, game.IsRemoved, game.Status));
    }

    [AvaloniaFact]
    public async Task An_open_session_of_a_removed_game_is_dropped()
    {
        var desk = await SiteScreens.SceneAsync();
        using var _ = desk;
        var id = desk.Kept("Hades").Id;
        desk.QueueSave("Hades");
        await desk.PlayAsync("Hades");

        await desk.Session.ForgetGameAsync(1);
        for (var i = 0; i < 3; i++)
        {
            desk.Clock.Advance(TimeSpan.FromMinutes(2));
            await desk.Session.Background.TickAsync();
        }

        await desk.CloseGamesAsync();

        Assert.DoesNotContain(desk.Outbox.Sessions, session => session.Game == id);
        Assert.DoesNotContain(desk.Outbox.Saves, save => save.Game == id);
        Assert.Null(desk.Kept("Hades").LastSession is { Minutes: > 91 } ? "counted" : null);
    }

    [AvaloniaFact]
    public async Task The_removal_is_told_in_english_too()
    {
        var (desk, edit) = await OpenAsync(GameTab.Details);
        using var _ = desk;
        desk.Texts.Language = Language.English;
        edit.RemoveCommand.Execute(null);

        await desk.Main.ConfirmDialogCommand.RunAsync();

        Assert.Equal("Hades left the library.", desk.Main.Announcer.Text);
        desk.Main.IsPreferences = true;
        var skipped = Assert.Single(desk.Main.Preferences.Skipped, game => game.Title == "Hades");
        Assert.Equal(("Removed by you", "Add again"), (skipped.Reason, skipped.AskAgainText));
    }

    // A3: the keyboard.

    private static void KeyboardIsThere(ShownWindow shown)
    {
        shown.Settle();
        shown.Settle();
        Assert.True(shown.Focused is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true },
            $"The focus is on: {shown.Focused?.GetType().Name ?? "nothing"} '{ShownWindow.NameOf(shown.Focused)}'");
    }

    private static Button Named(ShownWindow shown, string start) =>
        shown.Visible<Button>().First(button => ShownWindow.NameOf(button).StartsWith(start, StringComparison.Ordinal));

    private static void Activate(ShownWindow shown, Control control)
    {
        control.Focus(NavigationMethod.Tab);
        shown.Press(Key.Enter);
    }

    [AvaloniaFact]
    public async Task The_keyboard_stays_after_the_last_version_is_deleted()
    {
        using var shown = await ShownWindow.OpenAsync("site, game, saves");
        var desk = shown.Desk;
        Activate(shown, Named(shown, "Apagar versão"));
        Assert.True(desk.Main.HasDialog);

        await desk.Main.ConfirmDialogCommand.RunAsync();
        await Idle(desk);

        KeyboardIsThere(shown);
    }

    [AvaloniaFact]
    public async Task The_keyboard_stays_when_the_quota_turns_out_to_be_full()
    {
        using var shown = await ShownWindow.OpenAsync("site, game, saves");
        var desk = shown.Desk;
        desk.Server.Changes.Before = what =>
            what.StartsWith("send", StringComparison.Ordinal) ? Fail(ApiFailure.Rejected, "storage_full") : Task.CompletedTask;
        desk.Desktop.File = FileWith(desk, "slot.sav", [5, 5]);
        var edit = desk.Main.Library.Sheet.Edit;

        Activate(shown, Named(shown, "Escolher"));
        await TestDesk.Until(() => edit.HasSendError);

        KeyboardIsThere(shown);
    }

    [AvaloniaFact]
    public async Task The_keyboard_stays_after_trying_to_send_again()
    {
        using var shown = await ShownWindow.OpenAsync("edit, send failed");
        var desk = shown.Desk;
        desk.Server.Changes.Before = _ => Task.CompletedTask;

        Activate(shown, Named(shown, desk.Texts[TextKey.TryAgain]));
        await TestDesk.Until(() => desk.Main.Announcer.Text?.StartsWith("Save guardado", StringComparison.Ordinal) == true);
        await Idle(desk);

        KeyboardIsThere(shown);
    }

    [AvaloniaFact]
    public async Task The_keyboard_stays_after_downloading_to_another_folder()
    {
        using var shown = await ShownWindow.OpenAsync("edit, download refused");
        var desk = shown.Desk;
        desk.Desktop.Destination = desk.Data.Folder.FilePath("away.sav");
        var edit = desk.Main.Library.Sheet.Edit;

        Activate(shown, Named(shown, desk.Texts[TextKey.ChooseAnotherFolder]));
        await TestDesk.Until(() => !edit.HasDownloadError && File.Exists(desk.Desktop.Destination));

        KeyboardIsThere(shown);
    }

    [AvaloniaFact]
    public async Task The_keyboard_stays_after_the_review_and_colour_are_saved()
    {
        using var shown = await ShownWindow.OpenAsync("edit, no cover");
        var desk = shown.Desk;
        Activate(shown, shown.Visible<Button>().Single(button => button.Content as string == desk.Texts[TextKey.SaveReview]));
        await TestDesk.Until(() => desk.Main.Announcer.Text == "Review guardada.");
        await Idle(desk);

        KeyboardIsThere(shown);
    }
}
