using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.Tracking;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Cases taken from the plan of the library, the page of a game and the games to validate.</summary>
[Collection(nameof(TestDesk))]
public sealed class Pr4IndependentTests
{
    private const string Secret = "Secret Folder Name";

    private static FoundGame Loose(string title) => TestDesk.Game(title, store: GameStore.Folder, asks: true);

    private static void AssertNothingSaysIt(TestDesk desk) => Assert.DoesNotContain(
        desk.Library.Handler.Requests,
        request => request.Body.Contains(Secret, StringComparison.Ordinal) || request.Uri.ToString().Contains("Secret", StringComparison.Ordinal));

    [AvaloniaFact]
    public async Task A_folder_to_validate_stays_in_this_pc_through_play_restart_new_search_and_a_new_link()
    {
        using var data = new TemporaryData();
        using (var first = new TestDesk(data))
        {
            first.Finder.Games.Add(Loose(Secret));
            await first.ImportAsync();
            first.Programs.Running = [new RunningProgram(1, $"/pc/home/games/{Secret}/game.exe", ["game.exe"])];
            for (var i = 0; i < 6; i++)
            {
                first.Clock.Advance(TimeSpan.FromMinutes(1));
                await first.Session.Background.TickAsync();
            }

            Assert.Empty(first.Session.Background.Playing);
            Assert.Empty(first.Outbox.Sessions);
            Assert.Empty(first.Outbox.Saves);
            await first.Session.SendAsync();
            AssertNothingSaysIt(first);
        }

        using var desk = new TestDesk(data);
        desk.Finder.Games.Add(Loose(Secret));
        await desk.StartAsync();
        await desk.Session.SearchAsync();
        await desk.Session.UnlinkAsync();
        desk.Server.HasKey = true;
        await desk.Session.StartAsync();
        await desk.Session.SearchAsync();
        await desk.Session.SendAsync();

        Assert.Equal(LocalGameStatus.ToValidate, desk.Kept(Secret).Status);
        AssertNothingSaysIt(desk);
    }

    [AvaloniaFact]
    public async Task What_an_earlier_version_left_to_be_sent_for_a_folder_not_yet_validated_never_goes()
    {
        using var data = new TemporaryData();
        var log = new MemoryLog();
        var old = new LocalState(data.Folder, log);
        old.Merge([Loose(Secret)]);
        old.Save();
        // As the earlier version left it: still to be sent, with no word of the person.
        var file = data.Folder.FilePath("state.json");
        var text = File.ReadAllText(file);
        Assert.Contains("\"toValidate\"", text);
        File.WriteAllText(file, text.Replace("\"toValidate\"", "\"waiting\""));
        new Outbox(data.Folder, log).Record(Guid.NewGuid(), old.Games.Single().Id, DateTimeOffset.UnixEpoch, 30, isOpen: false);
        using var desk = new TestDesk(data);
        await desk.StartAsync();
        await desk.Session.SendAsync();
        await desk.Session.Background.SendAsync();

        Assert.Equal(LocalGameStatus.ToValidate, desk.Kept(Secret).Status);
        AssertNothingSaysIt(desk);
    }

    [AvaloniaFact]
    public async Task A_game_taken_out_of_the_account_on_the_site_leaves_the_library_of_the_app()
    {
        using var desk = await SiteScreens.SceneAsync();
        var library = desk.Main.Library;
        var here = desk.Session.Games.First(game => game is { Status: LocalGameStatus.InLibrary, GameId: not null }
            && desk.Server.Site.Games.Any(site => site.Id == game.GameId));
        var title = desk.Server.Site.Games.Single(site => site.Id == here.GameId).Title;
        var before = library.Cards.Count;

        desk.Server.Site.Games.RemoveAll(site => site.Id == here.GameId);
        await desk.Session.Library.RefreshAsync();

        Assert.DoesNotContain(library.Cards, card => card.Title == title);
        Assert.Equal(before - 1, library.Cards.Count);
    }

    [AvaloniaFact]
    public async Task The_open_page_of_a_game_taken_out_of_the_account_does_not_stay()
    {
        using var desk = await SiteScreens.SceneAsync();
        var library = desk.Main.Library;
        library.OpenCard(library.Cards.Single(card => card.Title == SiteScreens.Away));
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);
        Assert.True(library.ShowsGame);

        desk.Server.Site.Games.RemoveAll(game => game.Title == SiteScreens.Away);
        await desk.Session.Library.RefreshAsync();
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);

        Assert.False(library.ShowsGame && library.Sheet.HasHero, $"Still shown: {library.Sheet.Title}. {library.Sheet.NoteText}");
    }

    [AvaloniaFact]
    public async Task A_read_of_the_account_of_before_that_arrives_late_does_not_replace_the_new_one()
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
        site.Account = new SiteAccount("Outra", null);
        site.Games.Clear();
        site.Games.Add(FakeSite.Game(50, "New account game"));
        desk.Server.HasKey = true;
        await desk.Session.StartAsync();
        await TestDesk.Until(() => !desk.Session.Library.IsReading);
        held.SetResult();
        await old;

        Assert.Equal("Outra", desk.Session.Library.Library!.Account!.FirstName);
        Assert.Equal(["New account game"], desk.Session.Library.Library.Games.Select(game => game.Title));
        Assert.Equal("Outra", new LibraryCache(desk.Data.Folder, desk.Log).Load()!.Account!.FirstName);
    }

    [AvaloniaFact]
    public async Task A_secret_achievement_of_steam_shows_no_name_no_task_and_no_image()
    {
        using var desk = await SiteScreens.SceneAsync(prepare: site =>
        {
            site.Achievements.Clear();
            site.Achievements.Add(new SiteAchievement(
                1, "steam", 1, 1, AchievementDifficulty.Hard, 250, 0, AchievementState.Locked, null,
                new SiteSteamAchievement(null, null, null, 3.5, IsHidden: true)));
        });
        desk.Texts.Language = Language.Portuguese;
        var library = desk.Main.Library;
        library.OpenCard(library.Cards.Single(card => card.Title == SiteScreens.Away));
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);

        var hidden = Assert.Single(library.Sheet.Lines.OfType<AchievementHidden>());

        Assert.Equal("mais 1 conquista escondida", hidden.Text);
        Assert.Empty(library.Sheet.Lines.OfType<AchievementRow>());
        Assert.Empty(desk.Icons);
    }

    [AvaloniaFact]
    public async Task Values_at_the_edge_of_what_the_site_can_say_do_not_break_the_screens()
    {
        using var desk = await SiteScreens.SceneAsync(prepare: site =>
        {
            site.Achievements.Clear();
            site.Achievements.Add(new SiteAchievement(
                1, "hours", int.MaxValue, long.MaxValue, AchievementDifficulty.GodGamer, int.MaxValue, long.MaxValue,
                AchievementState.InProgress, DateTimeOffset.MaxValue, null));
            site.Achievements.Add(new SiteAchievement(
                2, "steam", 0, 0, AchievementDifficulty.Easy, 0, 0, AchievementState.Done, DateTimeOffset.MinValue,
                new SiteSteamAchievement(new SiteText("a", "a"), null, null, 1e308, false)));
            site.Saves.Clear();
            site.Saves.Add(new ServerSave(1, "s", long.MaxValue, DateTimeOffset.MinValue, int.MaxValue, null));
            site.Medals.Add(new SiteMedal("unknown", "nope", long.MaxValue, int.MaxValue, []));
            site.Medals.Add(new SiteMedal("level", "library", long.MaxValue, int.MaxValue, [1]));
        });
        var library = desk.Main.Library;
        library.OpenCard(library.Cards.Single(card => card.Title == SiteScreens.Away));
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);
        foreach (var tab in Enum.GetValues<GameTab>())
        {
            library.Sheet.Tab = tab;
        }

        desk.Main.ShowAchievements();

        Assert.NotEmpty(library.Sheet.Lines);
        Assert.NotEmpty(library.Sheet.Saves);
        Assert.NotEmpty(desk.Main.Achievements.Groups);
        Assert.DoesNotContain(desk.Log.Entries, entry => entry.Where.StartsWith("Library", StringComparison.Ordinal));
    }
}
