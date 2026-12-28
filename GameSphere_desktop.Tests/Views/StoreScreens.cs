using GameSphere_desktop.Discovery;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Stores;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>The hours of the stores: in the preferences, the confirmation, the games of Epic and the page of a game.</summary>
internal static class StoreScreens
{
    private const string Long = "Control Ultimate Edition with every expansion and the soundtrack of the game";

    public static void AddTo(Dictionary<string, Func<Task<TestDesk>>> all)
    {
        all["stores, no session"] = () => PreferencesAsync(session: false);
        all["stores, not linked"] = () => PreferencesAsync();
        all["stores, linked"] = () => LinkedAsync();
        all["stores, reading"] = () => LinkedAsync(async desk =>
        {
            var held = new TaskCompletionSource();
            desk.Server.Hours.Before = _ => held.Task;
            desk.Clock.Advance(TimeSpan.FromMinutes(11));
            desk.Main.Preferences.UpdateHoursCommand.Execute(null);
            await TestDesk.Until(() => desk.Session.Stores.IsReading);
        });
        all["stores, expired"] = () => LinkedAsync(desk =>
        {
            desk.Heroic.SignIn(desk.Clock.GetUtcNow());
            return AgainAsync(desk);
        });
        all["stores, unavailable"] = () => LinkedAsync(desk =>
        {
            desk.EpicAnswer = () => FakeHandler.Error(500);
            desk.Server.Hours.Before = what => what == "steam"
                ? Task.FromException(new ApiException(ApiFailure.Rejected, "steam_private"))
                : Task.CompletedTask;
            return AgainAsync(desk);
        });
        all["stores, offline"] = () => LinkedAsync(desk =>
        {
            desk.Server.Hours.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));
            desk.Heroic.Played(FakeHeroic.Native, ("Sugar", 500));
            return AgainAsync(desk);
        });
        all["stores, not unlinked"] = () => LinkedAsync(async desk =>
        {
            desk.Server.Hours.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));
            desk.Main.Preferences.CutEpicCommand.Execute(null);
            await desk.Main.ConfirmDialogCommand.RunAsync();
        });
        all["stores, unlink question"] = () => LinkedAsync(desk =>
        {
            desk.Main.Preferences.CutEpicCommand.Execute(null);
            return Task.CompletedTask;
        });
        all["epic, ask"] = () => PreferencesAsync(then: desk =>
        {
            desk.Main.Preferences.LinkEpicCommand.Execute(null);
            return Task.CompletedTask;
        });
        all["epic, asking"] = () => PreferencesAsync(then: async desk =>
        {
            var held = new TaskCompletionSource();
            desk.Server.Hours.Before = _ => held.Task;
            desk.Main.Preferences.LinkEpicCommand.Execute(null);
            desk.Main.ConfirmDialogCommand.Execute(null);
            await TestDesk.Until(() => desk.Main.Dialog is { IsBusy: true });
        });
        all["epic, no answer"] = () => PreferencesAsync(then: async desk =>
        {
            desk.EpicAnswer = () => FakeHandler.Error(500);
            desk.Main.Preferences.LinkEpicCommand.Execute(null);
            await desk.Main.ConfirmDialogCommand.RunAsync();
        });
        all["epic games"] = () => GamesAsync();
        all["epic games, picked and doubt"] = () => GamesAsync(async desk =>
        {
            desk.Server.Hours.Matches["GRIS"] = new MatchedGame(
                null, null, [FakeLibrary.Entry(1, "GRIS", 2018), FakeLibrary.Entry(2, "Gris", 2001)]);
            desk.Main.EpicGames.PickAllCommand.Execute(null);
            await desk.Main.EpicGames.JoinCommand.RunAsync();
        });
        all["epic games, not added"] = () => GamesAsync(async desk =>
        {
            desk.Server.Hours.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));
            desk.Main.EpicGames.PickAllCommand.Execute(null);
            await desk.Main.EpicGames.JoinCommand.RunAsync();
        });
        all["epic games, loading"] = () => LinkedAsync(async desk =>
        {
            var held = new TaskCompletionSource<HttpResponseMessage>();
            desk.EpicAnswer = () => held.Task.Result;
            desk.Main.ShowEpicGames();
            await TestDesk.Until(() => desk.Main.EpicGames.IsLoading);
        });
        all["epic games, none"] = () => LinkedAsync(async desk =>
        {
            desk.EpicAnswer = () => FakeHandler.Json("[]");
            await OpenGamesAsync(desk);
        });
        all["epic games, offline"] = () => LinkedAsync(async desk =>
        {
            desk.EpicAnswer = () => throw new HttpRequestException("No connection.");
            await OpenGamesAsync(desk);
        });
        all["site, game, epic hours"] = EpicHoursAsync;
    }

    private static async Task<TestDesk> PreferencesAsync(bool session = true, Func<TestDesk, Task>? then = null)
    {
        var desk = await Screens.LibraryAsync();
        await IdleAsync(desk);
        if (session)
        {
            desk.Heroic.SignIn(desk.Clock.GetUtcNow().AddDays(30));
        }

        desk.Main.IsPreferences = true;
        await TestDesk.Until(() => desk.Session.Stores.HasSession == session);
        if (then is not null)
        {
            await then(desk);
        }

        return desk;
    }

    private static Task<TestDesk> LinkedAsync(Func<TestDesk, Task>? then = null) => PreferencesAsync(then: async desk =>
    {
        await desk.Session.Stores.LinkEpicAsync();
        await IdleAsync(desk);
        if (then is not null)
        {
            await then(desk);
        }
    });

    private static Task<TestDesk> GamesAsync(Func<TestDesk, Task>? then = null) => LinkedAsync(async desk =>
    {
        desk.Heroic.Library(
            ("alan", "Alan Wake Remastered", false), ("control", Long, false), ("hades", "Hades", false), ("gris", "GRIS", false));
        desk.EpicAnswer = () => FakeHandler.Json(
            """
            [{"artifactId":"alan","totalTime":87000},{"artifactId":"control","totalTime":59100},{"artifactId":"hades","totalTime":163800},
             {"artifactId":"gris","totalTime":14400},{"artifactId":"unnamed","totalTime":600}]
            """);
        await OpenGamesAsync(desk);
        if (then is not null)
        {
            await then(desk);
        }
    });

    private static async Task OpenGamesAsync(TestDesk desk)
    {
        desk.Main.ShowEpicGames();
        await TestDesk.Until(() => !desk.Main.EpicGames.IsLoading);
    }

    private static async Task AgainAsync(TestDesk desk)
    {
        desk.Clock.Advance(TimeSpan.FromMinutes(11));
        await IdleAsync(desk);
        await desk.Session.Stores.UpdateAsync();
        await IdleAsync(desk);
    }

    private static Task IdleAsync(TestDesk desk) =>
        TestDesk.Until(() => !desk.Session.Stores.IsReading && !desk.Session.IsSending && !desk.Session.Library.IsReading);

    /// <summary>A game of Epic of which a later reading found time played without the app.</summary>
    private static async Task<TestDesk> EpicHoursAsync()
    {
        const string title = "Alan Wake Remastered";
        var desk = new TestDesk(texts: GameSphere_desktop.Localization.Texts.Shared, isLinked: false);
        desk.With(new FoundGame(title, GameStore.Heroic, "/pc/home/games/alan", null, null, false)
        {
            Heroic = new HeroicGame(HeroicRunner.Legendary, "alan"),
        });
        desk.Heroic.SignIn(desk.Clock.GetUtcNow().AddDays(30));
        desk.Heroic.Played(FakeHeroic.Native, ("alan", 60));
        desk.Heroic.Version("2.22.4");
        desk.EpicAnswer = () => FakeHandler.Json("""[{"artifactId":"alan","totalTime":83400}]""");
        await desk.ImportAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        await IdleAsync(desk);
        var id = desk.Kept(title).GameId!.Value;
        desk.Server.Site.Games.Clear();
        desk.Server.Site.Games.Add(SiteScreens.Game(id, title) with { PlayTime = Hours(1450) });
        await desk.Session.Library.RefreshAsync();
        await desk.Session.Stores.LinkEpicAsync();
        await IdleAsync(desk);
        desk.Heroic.Played(FakeHeroic.Native, ("alan", 162));
        desk.Server.Site.Games[0] = desk.Server.Site.Games[0] with { PlayTime = Hours(1450) };
        await AgainAsync(desk);
        desk.Server.Site.Games[0] = desk.Server.Site.Games[0] with { PlayTime = Hours(1552) };
        await desk.Session.Library.RefreshAsync();
        desk.Main.Library.OpenCard(desk.Main.Library.Cards.Single(card => card.Title == title));
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);
        desk.Main.Library.Sheet.Tab = GameTab.Hours;
        return desk;
    }

    private static SiteGameHours Hours(int minutes) => new(
        minutes, SitePlayTimeSource.Pc,
        [
            new SitePlayTimeRecord(SitePlayTimeSource.Pc, minutes, new DateTimeOffset(2026, 12, 22, 21, 0, 0, TimeSpan.Zero)),
            new SitePlayTimeRecord(SitePlayTimeSource.Epic, minutes, new DateTimeOffset(2026, 12, 22, 21, 0, 0, TimeSpan.Zero)),
        ]);
}
