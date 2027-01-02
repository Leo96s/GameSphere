using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>The library of the account, the page of a game and what stands around them.</summary>
internal static class SiteScreens
{
    public const string Away = "Outer Wilds";
    private static readonly DateTimeOffset Then = new(2026, 12, 20, 21, 45, 0, TimeSpan.Zero);

    public static void AddTo(Dictionary<string, Func<Task<TestDesk>>> all)
    {
        all["site, library"] = () => SceneAsync();
        all["site, library, no match"] = () => SceneAsync(desk =>
        {
            desk.Main.Library.Search = "nothing has this name";
            return Task.CompletedTask;
        });
        all["site, library, offline"] = () => SceneAsync(async desk =>
        {
            desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));
            await desk.Session.Library.RefreshAsync();
        });
        all["site, library, offline with changes"] = () => SceneAsync(async desk =>
        {
            desk.Session.KeepChange(PendingChange.Hours(1, "Hades", 90, desk.Clock.GetUtcNow()));
            desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));
            await desk.Session.Library.RefreshAsync();
        });
        all["site, library, changes lost"] = () => SceneAsync(desk =>
        {
            var now = desk.Clock.GetUtcNow();
            foreach (var change in new[]
            {
                PendingChange.Status(1, "Dave the Diver", SiteGameStatus.Paused, now),
                PendingChange.Hours(1, "Dave the Diver", 90, now),
                PendingChange.Source(1, "Dave the Diver", SitePlayTimeSource.Manual, now),
            })
            {
                desk.Outbox.QueueChange(change);
                desk.Outbox.ChangeRefused(desk.Outbox.Changes[^1], LostChange.Outdated, isTold: true);
            }

            return Task.CompletedTask;
        });
        all["site, library, stale"] = () => SceneAsync(async desk =>
        {
            desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Server));
            await desk.Session.Library.RefreshAsync();
        });
        all["site, library, loading"] = () => FreshAsync(_ => new TaskCompletionSource().Task);
        all["site, library, failed"] = () => FreshAsync(_ => Task.FromException(new ApiException(ApiFailure.Server)));
        all["site, library, loose folders"] = async () =>
        {
            var desk = new TestDesk(texts: Texts.Shared, isLinked: false);
            desk.With(TestDesk.Game("Hades"), new FoundGame("Farol de Inverno", GameStore.Folder, "/pc/disk/Farol de Inverno", null, null, false));
            await desk.ImportAsync();
            desk.Main.FirstImport.OpenAppCommand.Execute(null);
            return desk;
        };
        all["import, loose folders"] = async () =>
        {
            var desk = new TestDesk(texts: Texts.Shared, isLinked: false);
            desk.With(TestDesk.Game("Hades"), new FoundGame("Farol de Inverno", GameStore.Folder, "/pc/disk/Farol de Inverno", null, null, false));
            return await desk.ImportAsync();
        };
        all["site, game"] = () => SheetAsync("Dave the Diver", GameTab.Achievements);
        all["site, game, saves"] = () => SheetAsync("Hades", GameTab.Saves);
        all["site, game, hours"] = () => SheetAsync("Hades", GameTab.Hours);
        all["site, game, details"] = () => SheetAsync("Hades", GameTab.Details);
        all["site, game, not here"] = () => SheetAsync(
            Away, GameTab.Achievements, desk => desk.State.Settings = desk.State.Settings with { HasSearched = true });
        all["site, game, not searched"] = () => SheetAsync(
            Away, GameTab.Achievements, desk => desk.State.Settings = desk.State.Settings with { HasSearched = false });
        all["site, game, empty"] = () => SheetAsync("Celeste", GameTab.Saves, desk => desk.Server.Site.Saves.Clear());
        all["site, game, offline"] = () => SheetAsync(
            "Hades", GameTab.Achievements,
            desk => desk.Server.Site.Before = what => what.EndsWith(" 1", StringComparison.Ordinal)
                ? Task.FromException(new ApiException(ApiFailure.Offline))
                : Task.CompletedTask);
        all["site, game, never opened"] = () => SheetAsync(
            Away, GameTab.Achievements,
            desk => desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline)));
        all["site, validate"] = () => SceneAsync(desk =>
        {
            desk.Main.ShowValidate();
            return Task.CompletedTask;
        });
        all["site, achievements"] = () => SceneAsync(desk =>
        {
            desk.Main.ShowAchievements();
            return Task.CompletedTask;
        });
    }

    /// <summary>The account has the games of the background scene, with the same numbers, and one that is not in this PC.</summary>
    public static async Task<TestDesk> SceneAsync(Func<TestDesk, Task>? then = null, Action<FakeSite>? prepare = null)
    {
        var desk = await BackgroundScene.OpenAsync(Texts.Shared);
        await TestDesk.Until(() => !desk.Session.Library.IsReading);
        var site = desk.Server.Site;
        site.Games.Clear();
        string[] titles =
            ["Hades", "Dave the Diver", "The Last of Us Part I", BackgroundScene.Long, "Elden Ring", "Stardew Valley", "Celeste", "Portal 2"];
        for (var i = 0; i < titles.Length; i++)
        {
            site.Games.Add(Game(i + 1, titles[i]));
        }

        site.Games.Add(Game(9, Away) with
        {
            Status = SiteGameStatus.Finished, Genres = ["puzzle"], UpdatedAt = Then.AddDays(1), Progress = new SiteCardProgress(0, 0, null),
            PlayTime = new SiteGameHours(1800, SitePlayTimeSource.Manual, []),
        });
        site.Achievements.Clear();
        site.Achievements.AddRange(Achievements());
        prepare?.Invoke(site);
        await desk.Session.Library.RefreshAsync();
        if (then is not null)
        {
            await then(desk);
        }

        return desk;
    }

    public static Task<TestDesk> SheetAsync(string title, GameTab tab, Action<TestDesk>? prepare = null) => SceneAsync(async desk =>
    {
        prepare?.Invoke(desk);
        desk.Main.Library.OpenCard(desk.Main.Library.Cards.Single(card => card.Title == title));
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);
        desk.Main.Library.Sheet.Tab = tab;
    });

    public static SiteGame Game(int id, string title) => FakeSite.Game(id, title) with
    {
        Status = SiteGameStatus.Playing, Genres = ["action", "rpg"], UpdatedAt = Then.AddDays(-id),
        PlayTime = new SiteGameHours(
            id * 90, SitePlayTimeSource.Pc,
            [new SitePlayTimeRecord(SitePlayTimeSource.Pc, id * 90, Then), new SitePlayTimeRecord(SitePlayTimeSource.Manual, 600, Then)]),
        Length = new SiteGameLength(21 * 60, 34 * 60, 58 * 60, false, [new SiteAddOn("In the Jungle", 300)]),
        Review = new SiteReview(8, "The restaurant at night is a break from the dives.", Then),
        Progress = new SiteCardProgress(2, 5, Then.AddDays(-id)),
    };

    public static SiteAchievement[] Achievements() =>
    [
        new(1, "hours", 1, 5, AchievementDifficulty.Easy, 50, 5, AchievementState.Done, Then, null),
        new(2, "hours", 2, 20, AchievementDifficulty.Medium, 100, 9, AchievementState.InProgress, null, null),
        new(3, "fish", 1, 100, AchievementDifficulty.Hard, 250, 0, AchievementState.Locked, null, null),
        new(4, "steam", 1, 1, AchievementDifficulty.Easy, 50, 1, AchievementState.Done, Then, new SiteSteamAchievement(
            new SiteText("Primeiros passos", "First steps"), new SiteText("Termina a primeira zona", "Finish the first area"),
            "https://shared.akamai.steamstatic.com/a.jpg", 81.4, false)),
        new(5, "steam", 1, 1, AchievementDifficulty.Hard, 250, 0, AchievementState.Locked, null,
            new SiteSteamAchievement(null, null, null, 0.05, true)),
    ];

    private static async Task<TestDesk> FreshAsync(Func<string, Task> before)
    {
        var desk = new TestDesk(texts: Texts.Shared);
        desk.Server.Site.Before = before;
        await desk.Main.StartAsync();
        return desk;
    }
}
