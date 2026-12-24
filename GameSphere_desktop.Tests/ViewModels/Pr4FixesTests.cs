using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>What the review of the library found.</summary>
[Collection(nameof(TestDesk))]
public sealed class Pr4FixesTests
{
    public Pr4FixesTests() => Texts.Shared.Language = Language.Portuguese;

    private static LibraryCardViewModel Card(TestDesk desk, string title) => desk.Main.Library.Cards.Single(card => card.Title == title);

    private static void SelectAnother(LibraryViewModel library, string than) =>
        library.Selected = library.Games.First(game => game.Title != than);

    [AvaloniaTheory]
    [InlineData("Hades")]
    [InlineData("Elden Ring")]
    public async Task The_gear_and_see_why_act_on_the_game_of_the_page(string title)
    {
        using var desk = await SiteScreens.SheetAsync(title, GameTab.Achievements);
        var library = desk.Main.Library;
        SelectAnother(library, title);

        if (title == "Hades")
        {
            library.GearCommand.Execute(null);
        }
        else
        {
            library.Sheet.NoteCommand.Execute(null);
        }

        Assert.True(library.ShowsPc);
        Assert.Equal(title, library.Selected!.Title);
    }

    [AvaloniaFact]
    public async Task Choosing_the_save_asks_about_the_game_of_the_page()
    {
        using var desk = await SiteScreens.SheetAsync("Dave the Diver", GameTab.Achievements);
        var library = desk.Main.Library;
        SelectAnother(library, "Dave the Diver");

        library.Sheet.NoteCommand.Execute(null);

        Assert.Contains("Dave the Diver", library.Question!.Title);
    }

    [AvaloniaFact]
    public async Task A_refused_key_in_a_reading_unlinks_the_pc_and_deletes_the_key()
    {
        using var desk = await SiteScreens.SceneAsync();
        desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Unauthorized));

        await desk.Session.Library.RefreshAsync();

        Assert.False(desk.Session.IsLinked);
        await TestDesk.Until(() => desk.Server.ForgottenKeys == 1);
    }

    [AvaloniaFact]
    public async Task A_refused_key_of_a_link_of_before_leaves_the_new_one()
    {
        using var desk = await SiteScreens.SceneAsync();
        var site = desk.Server.Site;
        var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        site.Asked.Clear();
        site.Before = what => what == "medals" && !held.Task.IsCompleted ? held.Task : Task.CompletedTask;
        var old = desk.Session.Library.RefreshAsync();
        await TestDesk.Until(() => site.Asked.Contains("medals"));
        await desk.Session.UnlinkAsync();
        site.Before = _ => Task.CompletedTask;
        desk.Server.HasKey = true;
        await desk.Session.StartAsync();

        held.SetException(new ApiException(ApiFailure.Unauthorized));
        await old;

        Assert.True(desk.Session.IsLinked);
        // Only the one of the unlinking.
        Assert.Equal(1, desk.Server.ForgottenKeys);
    }

    [AvaloniaFact]
    public async Task A_game_added_after_the_reading_began_stays_and_without_an_answer_nothing_leaves()
    {
        using var desk = await SiteScreens.SceneAsync();
        var site = desk.Server.Site;
        var library = desk.Main.Library;
        var count = library.Cards.Count;
        site.Games.RemoveAll(game => game.Title == "Hades");
        site.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));

        await desk.Session.Library.RefreshAsync();

        Assert.Equal(count, library.Cards.Count);

        // The next reading is held, and so is the one that the new game asks for.
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var second = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var readings = 0;
        site.Before = what => what != "medals" ? Task.CompletedTask
            : Interlocked.Increment(ref readings) == 1 ? first.Task : second.Task;
        var reading = desk.Session.Library.RefreshAsync();
        await TestDesk.Until(() => Volatile.Read(ref readings) == 1);
        desk.Library.Known("Late game", 40);
        desk.Finder.Games.Add(TestDesk.Game("Late game"));
        await desk.Session.SearchAsync();
        Assert.Equal(LocalGameStatus.InLibrary, desk.Kept("Late game").Status);
        first.SetResult();
        await TestDesk.Until(() => Volatile.Read(ref readings) == 2);

        Assert.DoesNotContain(library.Cards, card => card.Title == "Hades");
        Assert.Contains(library.Cards, card => card.Title == "Late game");
        Assert.Equal(LocalGameStatus.InLibrary, desk.Kept("Hades").Status);
        second.SetResult();
        await reading;
    }

    [AvaloniaFact]
    public async Task The_page_of_a_game_taken_out_closes_and_says_why()
    {
        using var desk = await SiteScreens.SheetAsync("Hades", GameTab.Achievements);
        desk.Server.Site.Games.RemoveAll(game => game.Title == "Hades");

        await desk.Session.Library.RefreshAsync();

        Assert.True(desk.Main.Library.ShowsCards);
        Assert.Equal("Este jogo já não está na tua biblioteca.", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task A_cover_that_failed_is_asked_again_only_after_another_reading()
    {
        using var desk = await SiteScreens.SceneAsync();
        var site = desk.Server.Site;
        var cover = "/library/9/cover/00000000-0000-0000-0000-000000000009";
        site.Games[^1] = site.Games[^1] with { CoverUrl = cover };
        site.Before = what => what.StartsWith("cover ", StringComparison.Ordinal)
            ? Task.FromException(new ApiException(ApiFailure.Server))
            : Task.CompletedTask;
        site.Asked.Clear();
        await desk.Session.Library.RefreshAsync();
        int Asks()
        {
            lock (site.Asked)
            {
                return site.Asked.Count(what => what == $"cover {cover}");
            }
        }

        var card = Card(desk, SiteScreens.Away);
        card.PropertyChanged += (_, _) => _ = card.Cover.Path;
        card.Cover.PropertyChanged += (_, _) => _ = card.Cover.Path;
        _ = card.Cover.Path;
        await TestDesk.Until(() => desk.Log.Entries.Any(entry => entry.Where == "LibraryReader.Cover"));
        _ = card.Cover.Path;
        Assert.Equal(1, Asks());

        await desk.Session.Library.RefreshAsync();
        await TestDesk.Until(() => Asks() == 2);
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(2, Asks());
    }

    [AvaloniaFact]
    public async Task A_sentence_has_the_day_in_small_letters()
    {
        using var desk = await SiteScreens.SceneAsync();
        desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));

        await desk.Session.Library.RefreshAsync();

        Assert.StartsWith("Sem ligação. Esta é a biblioteca de hoje, ", desk.Main.Library.SiteNote);
    }

    [AvaloniaFact]
    public async Task While_the_page_is_read_it_shows_what_the_library_already_has()
    {
        using var desk = await SiteScreens.SceneAsync();
        desk.Server.Site.Before = what => what.StartsWith("game ", StringComparison.Ordinal)
            ? new TaskCompletionSource().Task
            : Task.CompletedTask;

        desk.Main.Library.OpenCard(Card(desk, "Hades"));
        var sheet = desk.Main.Library.Sheet;

        Assert.Equal(("2/5", "há 4 dias", "-"), (sheet.Achievements, sheet.LastSave, sheet.Xp));
        Assert.Equal((true, 0.4), (sheet.HasBlocks, sheet.Ratio));
    }

    private static FoundGame Loose() => new("Hades", GameStore.Folder, "/games/Hades", null, null, true);

    private static FoundGame OfStore() => new("Hades", GameStore.Epic, "/epic/Hades", null, 90, false);

    [Fact]
    public void A_skipped_folder_that_nobody_decided_does_not_hide_a_game_of_a_store()
    {
        using var data = new TemporaryData();
        var state = Skipped(data, "isDecided", isSet: false);
        state.Merge([Loose()]);
        Assert.Equal(LocalGameStatus.Skipped, state.Games.Single().Status);

        state.Merge([OfStore()]);

        Assert.Equal((LocalGameStatus.Waiting, GameStore.Epic), (state.Games.Single().Status, state.Games.Single().Store));
    }

    [Theory]
    [InlineData("isValidated")]
    [InlineData("isDecided")]
    public void A_skipped_folder_that_was_validated_or_decided_stays_skipped(string flag)
    {
        using var data = new TemporaryData();
        var state = Skipped(data, flag, isSet: true);

        state.Merge([OfStore()]);

        Assert.Equal(LocalGameStatus.Skipped, state.Games.Single().Status);
    }

    // As the file keeps a folder that the person left out.
    private static LocalState Skipped(TemporaryData data, string flag, bool isSet)
    {
        var first = new LocalState(data.Folder, new MemoryLog());
        first.Merge([Loose()]);
        first.Save();
        var file = data.Folder.FilePath("state.json");
        var text = File.ReadAllText(file);
        Assert.Contains("\"toValidate\"", text);
        Assert.Contains($"\"{flag}\": false", text);
        text = text.Replace("\"toValidate\"", "\"skipped\"");
        File.WriteAllText(file, isSet ? text.Replace($"\"{flag}\": false", $"\"{flag}\": true") : text);
        return new LocalState(data.Folder, new MemoryLog());
    }

    [AvaloniaFact]
    public async Task An_equal_answer_of_the_site_does_not_make_the_rows_of_the_medals_again()
    {
        using var desk = await SiteScreens.SceneAsync();
        var page = desk.Main.Achievements;
        var medal = page.Groups[0].Medals[0];
        var general = page.General[0];
        var (steps, details) = (medal.Steps, general.Details);

        desk.Server.Site.Medals[0] = desk.Server.Site.Medals[0] with { Goals = [.. desk.Server.Site.Medals[0].Goals] };
        await desk.Session.Library.RefreshAsync();

        Assert.NotEmpty(steps);
        Assert.NotEmpty(details);
        Assert.Same(steps, medal.Steps);
        Assert.Same(details, general.Details);

        desk.Server.Site.Medals[0] = desk.Server.Site.Medals[0] with { Value = desk.Server.Site.Medals[0].Goals[^1] };
        await desk.Session.Library.RefreshAsync();

        Assert.All(medal.Steps, step => Assert.True(step.IsReached));
    }

    [AvaloniaFact]
    public async Task Opening_a_game_that_the_site_no_longer_has_reads_the_library_again()
    {
        using var desk = await SiteScreens.SceneAsync();
        desk.Server.Site.Games.RemoveAll(game => game.Title == "Hades");

        desk.Main.Library.OpenCard(Card(desk, "Hades"));
        await TestDesk.Until(() => desk.Main.Library.Cards.All(card => card.Title != "Hades"));

        Assert.True(desk.Main.Library.ShowsCards);
        Assert.Equal("Este jogo já não está na tua biblioteca.", desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task Coming_back_to_the_window_shows_what_changed_on_the_site_but_not_at_every_moment()
    {
        using var desk = await SiteScreens.SceneAsync();
        using var shown = new ShownWindow(desk);
        int Asked() => desk.Server.Site.Asked.Count(what => what == "page 1");
        var before = Asked();
        desk.Server.Site.Games.RemoveAll(game => game.Title == "Hades");

        desk.Main.ComeBack();
        await TestDesk.Until(() => !desk.Session.Library.IsReading);
        Assert.Equal(before, Asked());

        desk.Clock.Advance(TimeSpan.FromSeconds(16));
        desk.Main.ComeBack();
        await TestDesk.Until(() => desk.Main.Library.Cards.All(card => card.Title != "Hades"));

        Assert.Equal(before + 1, Asked());
    }

    [AvaloniaFact]
    public async Task Coming_back_to_the_window_does_not_hurry_the_site_that_failed()
    {
        using var desk = await SiteScreens.SceneAsync();
        desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Limited));
        await desk.Session.Library.RefreshAsync();
        var before = desk.Server.Site.Asked.Count;
        desk.Clock.Advance(TimeSpan.FromMilliseconds(1));

        desk.Main.ComeBack();

        Assert.False(desk.Session.Library.IsReading);
        Assert.Equal(before, desk.Server.Site.Asked.Count);
    }

    [AvaloniaFact]
    public async Task A_site_that_lists_a_game_it_does_not_find_is_not_asked_without_end()
    {
        using var desk = await SiteScreens.SceneAsync();
        int Asked() => desk.Server.Site.Asked.Count(what => what == "page 1");
        var before = Asked();
        desk.Server.Site.Before = what => what.StartsWith("game ", StringComparison.Ordinal)
            ? Task.FromException(new ApiException(ApiFailure.Rejected, "game_not_found"))
            : Task.CompletedTask;

        desk.Main.Library.OpenCard(Card(desk, "Hades"));
        await Task.Delay(300, TestContext.Current.CancellationToken);
        await TestDesk.Until(() => !desk.Session.Library.IsReading && !desk.Session.Library.IsReadingGame);

        Assert.Equal(before + 1, Asked());
        Assert.True(desk.Main.Library.ShowsGame);
    }

    [AvaloniaFact]
    public async Task Without_an_account_no_image_is_asked_for_so_none_is_kept_after_unlinking()
    {
        using var desk = await SiteScreens.SceneAsync();
        const string Cover = "https://images.igdb.com/igdb/image/upload/t_cover_big_2x/co1.jpg";
        const string Icon = "https://shared.akamai.steamstatic.com/a.jpg";
        await desk.Session.GetCoverAsync(Cover);
        Assert.Contains(Cover, desk.CoversAsked);
        desk.CoversAsked.Clear();

        Assert.Null(await desk.Session.UnlinkAsync());
        await desk.Session.GetCoverAsync(Cover);
        await desk.Session.GetIconAsync(Icon);

        Assert.Empty(desk.CoversAsked);
        Assert.DoesNotContain(Icon, desk.Icons);
    }
}
