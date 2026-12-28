using Avalonia.Headless.XUnit;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Stores;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.ViewModels;

[Collection(nameof(TestDesk))]
public sealed class StoreScreenTests
{
    private const string Totals =
        """[{"artifactId":"alan","totalTime":87000},{"artifactId":"gris","totalTime":14400}]""";

    [AvaloniaFact]
    public async Task Epic_is_asked_nothing_before_the_person_confirms()
    {
        using var desk = await PreferencesAsync();

        desk.Main.Preferences.LinkEpicCommand.Execute(null);

        Assert.NotNull(desk.Main.Dialog);
        Assert.Empty(desk.EpicHandler.Requests);
        desk.Main.CancelDialogCommand.Execute(null);
        await IdleAsync(desk);
        Assert.Null(desk.Main.Dialog);
        Assert.Empty(desk.EpicHandler.Requests);
        Assert.False(desk.Session.Stores.State.IsEpicLinked);
    }

    [AvaloniaFact]
    public async Task The_question_stays_with_the_reason_until_linking_works()
    {
        using var desk = await PreferencesAsync();
        desk.EpicAnswer = () => FakeHandler.Error(500);
        desk.Main.Preferences.LinkEpicCommand.Execute(null);

        await desk.Main.ConfirmDialogCommand.RunAsync();

        var dialog = desk.Main.Dialog!;
        Assert.Equal(desk.Texts[TextKey.EpicNoAnswer], dialog.Error);
        Assert.Equal(desk.Texts[TextKey.TryAgain], dialog.ConfirmText);
        desk.EpicAnswer = () => FakeHandler.Json(Totals);
        await desk.Main.ConfirmDialogCommand.RunAsync();
        Assert.Null(desk.Main.Dialog);
        Assert.True(desk.Session.Stores.State.IsEpicLinked);
        Assert.True(desk.Main.Preferences.ShowsChooseEpic);
    }

    [AvaloniaFact]
    public async Task The_question_cannot_be_cancelled_while_it_links()
    {
        using var desk = await PreferencesAsync();
        var held = new TaskCompletionSource();
        desk.Server.Hours.Before = _ => held.Task;
        desk.Main.Preferences.LinkEpicCommand.Execute(null);
        var linking = desk.Main.ConfirmDialogCommand.RunAsync();
        await TestDesk.Until(() => desk.Main.Dialog is { IsBusy: true });

        desk.Main.CancelDialogCommand.Execute(null);

        Assert.NotNull(desk.Main.Dialog);
        held.SetResult();
        await linking;
        Assert.Null(desk.Main.Dialog);
    }

    [AvaloniaFact]
    public async Task Unlinking_asks_first()
    {
        using var desk = await LinkedAsync();

        desk.Main.Preferences.CutEpicCommand.Execute(null);

        Assert.DoesNotContain("delete epic", desk.Server.Hours.Asked);
        await desk.Main.ConfirmDialogCommand.RunAsync();
        Assert.Contains("delete epic", desk.Server.Hours.Asked);
        Assert.True(desk.Main.Preferences.ShowsLinkEpic);
    }

    [AvaloniaFact]
    public async Task Updating_too_soon_says_when_the_hours_were_read()
    {
        using var desk = await LinkedAsync();

        await desk.Main.Preferences.UpdateHoursCommand.RunAsync();

        var asked = desk.Session.Stores.State.AskedAt!.Value;
        var moment = desk.Texts.MomentInline(
            TimeZoneInfo.ConvertTime(asked, desk.Clock.LocalTimeZone), desk.Clock.GetLocalNow());
        Assert.Equal(desk.Texts.With(TextKey.HoursReadRecently, moment), desk.Main.Announcer.Text);
    }

    [AvaloniaFact]
    public async Task Nothing_of_the_games_is_sent_before_the_person_adds_them()
    {
        using var desk = await GamesAsync();
        var games = desk.Main.EpicGames;

        Assert.Equal(["Alan Wake Remastered", "GRIS"], games.Rows.Select(row => row.Title));
        Assert.False(games.JoinCommand.CanExecute(null));
        games.PickAllCommand.Execute(null);
        Assert.DoesNotContain(desk.Server.Hours.Asked, what => what.StartsWith("match ") || what.StartsWith("import "));

        await games.JoinCommand.RunAsync();

        Assert.All(desk.Server.Hours.Imported, game => Assert.Null(game.Minutes));
        Assert.Contains(desk.Server.Hours.Sends, send => send.EndsWith(" epic 1450", StringComparison.Ordinal));
        Assert.Same(desk.Main.Library, desk.Main.Screen);
    }

    [AvaloniaFact]
    public async Task A_name_of_two_games_waits_for_the_answer_while_the_others_are_added()
    {
        using var desk = await GamesAsync();
        var games = desk.Main.EpicGames;
        desk.Server.Hours.Matches["GRIS"] = new MatchedGame(
            null, null, [FakeLibrary.Entry(1, "GRIS", 2018), FakeLibrary.Entry(2, "Gris", 2001)]);
        games.PickAllCommand.Execute(null);

        await games.JoinCommand.RunAsync();

        var row = Assert.Single(games.Rows);
        Assert.True(row.HasDoubt);
        Assert.False(games.JoinCommand.CanExecute(null));
        Assert.Same(games, desk.Main.Screen);
        Assert.Equal(["Alan Wake Remastered"], desk.Server.Hours.Imported.Select(game => game.Title));

        row.Doubt!.Options[0].IsPicked = true;
        await games.JoinCommand.RunAsync();

        Assert.Equal(["Alan Wake Remastered", "GRIS"], desk.Server.Hours.Imported.Select(game => game.Title));
        Assert.Same(desk.Main.Library, desk.Main.Screen);
    }

    private static async Task<TestDesk> PreferencesAsync()
    {
        var desk = new TestDesk(isLinked: false);
        desk.With(new FoundGame("Hades", GameStore.Heroic, "/pc/home/games/hades", null, null, false)
        {
            Heroic = new HeroicGame(HeroicRunner.Legendary, "other"),
        });
        desk.Heroic.SignIn(desk.Clock.GetUtcNow().AddDays(30));
        desk.EpicAnswer = () => FakeHandler.Json(Totals);
        await desk.ImportAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        await IdleAsync(desk);
        desk.Main.IsPreferences = true;
        await TestDesk.Until(() => desk.Session.Stores.HasSession);
        return desk;
    }

    private static async Task<TestDesk> LinkedAsync()
    {
        var desk = await PreferencesAsync();
        await desk.Session.Stores.LinkEpicAsync();
        await IdleAsync(desk);
        return desk;
    }

    private static async Task<TestDesk> GamesAsync()
    {
        var desk = await LinkedAsync();
        desk.Heroic.Library(("alan", "Alan Wake Remastered", false), ("gris", "GRIS", false));
        desk.Main.ShowEpicGames();
        await TestDesk.Until(() => !desk.Main.EpicGames.IsLoading);
        return desk;
    }

    private static Task IdleAsync(TestDesk desk) =>
        TestDesk.Until(() => !desk.Session.Stores.IsReading && !desk.Session.IsSending && !desk.Session.Library.IsReading);
}
