using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>The states of what is changed on the page of a game.</summary>
internal static class EditScreens
{
    public static void AddTo(Dictionary<string, Func<Task<TestDesk>>> all)
    {
        all["edit, no cover"] = () => SiteScreens.SheetAsync("Hades", GameTab.Details);
        all["edit, offline"] = () => OfflineAsync(GameTab.Details);
        all["edit, hours offline"] = () => OfflineAsync(GameTab.Hours);
        all["edit, review failed"] = () => ThenAsync(GameTab.Details, async (desk, edit) =>
        {
            desk.Server.Changes.Before = _ => Task.FromException(new ApiException(ApiFailure.Server));
            await edit.SaveReviewCommand.RunAsync();
        });
        all["edit, hours wrong"] = () => ThenAsync(GameTab.Hours, async (_, edit) =>
        {
            edit.Minutes = "99";
            await edit.SaveHoursCommand.RunAsync();
        });
        all["edit, remove question"] = () => ThenAsync(GameTab.Details, (_, edit) =>
        {
            edit.RemoveCommand.Execute(null);
            return Task.CompletedTask;
        });
        all["edit, not removed"] = () => ThenAsync(GameTab.Details, async (desk, edit) =>
        {
            desk.Server.Changes.Before = _ => Task.FromException(new ApiException(ApiFailure.Server));
            edit.RemoveCommand.Execute(null);
            await desk.Main.ConfirmDialogCommand.RunAsync();
        });
        all["edit, removed, preferences"] = () => ThenAsync(GameTab.Details, async (desk, edit) =>
        {
            edit.RemoveCommand.Execute(null);
            await desk.Main.ConfirmDialogCommand.RunAsync();
            desk.Main.IsPreferences = true;
        });
        all["edit, send failed"] = () => ThenAsync(GameTab.Saves, async (desk, edit) =>
        {
            desk.Desktop.File = SaveFile(desk);
            desk.Server.Changes.Before = what => what.StartsWith("send", StringComparison.Ordinal)
                ? Task.FromException(new ApiException(ApiFailure.Server))
                : Task.CompletedTask;
            await edit.SendSaveCommand.RunAsync();
        });
        all["edit, sending"] = () => ThenAsync(GameTab.Saves, (desk, edit) =>
        {
            desk.Desktop.File = SaveFile(desk);
            desk.Server.Changes.Before = what => what.StartsWith("send", StringComparison.Ordinal)
                ? new TaskCompletionSource().Task
                : Task.CompletedTask;
            edit.SendSaveCommand.Execute(null);
            return TestDesk.Until(() => edit.IsSending);
        });
        all["edit, full"] = () => SiteScreens.SheetAsync("Hades", GameTab.Saves, desk =>
            desk.Server.Changes.Storage = new SiteStorage(1024L * 1024 * 1024, 1024L * 1024 * 1024, []));
        all["edit, download refused"] = () => ThenAsync(GameTab.Saves, async (desk, edit) =>
        {
            var game = desk.State.Games.Single(found => found.Title == "Hades");
            desk.Desktop.Destination = Path.Combine(game.Path, "copy.sav");
            await edit.Versions[0].DownloadCommand.RunAsync();
        });
        all["edit, delete version"] = () => ThenAsync(GameTab.Saves, (_, edit) =>
        {
            edit.Versions[0].DeleteCommand.Execute(null);
            return Task.CompletedTask;
        });
        all["add"] = () => AddAsync("Hades");
        all["add, by hand"] = () => AddAsync("Farol da Ilha");
        all["add, no catalogue"] = () => AddAsync("Hades", desk => desk.Server.Others.Before = _ => Fail(ApiFailure.Server));
        all["add, searching"] = () => SiteScreens.SceneAsync(async desk =>
        {
            desk.Server.Others.Before = _ => new TaskCompletionSource().Task;
            desk.Main.ShowAddGame();
            desk.Main.AddGame.Query = "Hades";
            desk.Main.AddGame.SearchCommand.Execute(null);
            await TestDesk.Until(() => desk.Main.AddGame.IsSearching);
        });
        all["add, taken"] = () => SiteScreens.SceneAsync(async desk =>
        {
            desk.Main.ShowAddGame();
            desk.Main.AddGame.Query = "Nothing has this name";
            await desk.Main.AddGame.SearchCommand.RunAsync();
            (desk.Main.AddGame.Title, desk.Main.AddGame.Date) = ("Celeste", "99/99/9999");
            await desk.Main.AddGame.AddCommand.RunAsync();
            desk.Main.AddGame.Date = "";
            await desk.Main.AddGame.AddCommand.RunAsync();
        });
        all["add, offline"] = () => OfflinePageAsync(desk => desk.Main.ShowAddGame());
        all["steam"] = () => PageAsync(desk => desk.Main.ShowSteam(), desk => !desk.Main.Steam.IsLoading);
        all["steam, not linked"] = () => PageAsync(
            desk => desk.Main.ShowSteam(), desk => !desk.Main.Steam.IsLoading,
            desk => desk.Server.Others.Steam = new SiteSteam(true, false, null, 0));
        all["steam, not available"] = () => PageAsync(
            desk => desk.Main.ShowSteam(), desk => !desk.Main.Steam.IsLoading,
            desk => desk.Server.Others.Steam = new SiteSteam(false, false, null, 0));
        all["steam, private"] = () => SiteScreens.SceneAsync(async desk =>
        {
            desk.Main.ShowSteam();
            await TestDesk.Until(() => !desk.Main.Steam.IsLoading && !desk.Session.Stores.IsReading);
            desk.Server.Hours.Before = _ => Task.FromException(new ApiException(ApiFailure.Rejected, "steam_private"));
            await desk.Main.Steam.UpdateCommand.RunAsync();
        });
        all["steam, failed"] = () => PageAsync(
            desk => desk.Main.ShowSteam(), desk => !desk.Main.Steam.IsLoading,
            desk => desk.Server.Others.Before = _ => Fail(ApiFailure.Server));
        all["steam games"] = () => SteamGamesAsync();
        all["steam games, picked and failed"] = () => SteamGamesAsync(async desk =>
        {
            desk.Main.SteamGames.Rows[0].IsPicked = true;
            desk.Server.Others.Before = what => what.StartsWith("steam import", StringComparison.Ordinal)
                ? Fail(ApiFailure.Server)
                : Task.CompletedTask;
            await desk.Main.SteamGames.ImportCommand.RunAsync();
        });
        all["steam games, none"] = () => PageAsync(
            desk => desk.Main.ShowSteamGames(), desk => !desk.Main.SteamGames.IsLoading,
            desk => desk.Server.Others.Owned.Clear());
        all["steam games, loading"] = () => PageAsync(
            desk => desk.Main.ShowSteamGames(), desk => desk.Main.SteamGames.IsLoading,
            desk => desk.Server.Others.Before = _ => new TaskCompletionSource().Task);
        all["steam games, not linked"] = () => PageAsync(
            desk => desk.Main.ShowSteamGames(), desk => !desk.Main.SteamGames.IsLoading,
            desk => desk.Server.Others.Before = _ => Task.FromException(new ApiException(ApiFailure.Rejected, "steam_not_linked")));
        all["steam games, one of them"] = () => ThenAsync(GameTab.Hours, async (desk, edit) =>
        {
            edit.ChooseSteamGameCommand.Execute(null);
            await TestDesk.Until(() => !desk.Main.SteamGames.IsLoading);
        });
        all["steam games, change question"] = () => ThenAsync(GameTab.Hours, async (desk, edit) =>
        {
            var index = desk.Server.Site.Games.FindIndex(game => game.Title == "Hades");
            var game = desk.Server.Site.Games[index];
            desk.Server.Site.Games[index] = game with
            {
                PlayTime = game.PlayTime with
                {
                    Sources = [.. game.PlayTime.Sources, new SitePlayTimeRecord(SitePlayTimeSource.Steam, 60, DateTimeOffset.UnixEpoch)],
                },
            };
            await desk.Session.Library.RefreshAsync();
            await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);
            edit.ChooseSteamGameCommand.Execute(null);
            await TestDesk.Until(() => !desk.Main.SteamGames.IsLoading);
            await desk.Main.SteamGames.Rows[0].UseCommand.RunAsync();
        });
        all["contact"] = () => ContactAsync();
        all["contact, empty"] = () => PageAsync(desk => desk.Main.ShowContact(), _ => true);
        all["contact, wrong"] = () => ContactAsync(async desk =>
        {
            desk.Main.Contact.Message = "short";
            await desk.Main.Contact.SendCommand.RunAsync();
        });
        all["contact, too large"] = () => ContactAsync(async desk =>
        {
            desk.Server.Others.Before = _ =>
                Task.FromException(new ApiException(ApiFailure.Rejected, "contact_save_too_large", status: 413));
            desk.Main.Contact.IncludeSave = true;
            await desk.Main.Contact.SendCommand.RunAsync();
        });
        all["contact, sent"] = () => ContactAsync(desk => desk.Main.Contact.SendCommand.RunAsync());
        all["contact, offline"] = () => OfflinePageAsync(desk => desk.Main.ShowContact());
        all["pcs"] = () => PageAsync(desk => desk.Main.ShowPcs(), desk => !desk.Main.Pcs.IsLoading);
        all["pcs, only this"] = () => PageAsync(
            desk => desk.Main.ShowPcs(), desk => !desk.Main.Pcs.IsLoading,
            desk => desk.Server.Others.Pcs.RemoveAll(pc => pc.Id != 1));
        all["pcs, failed"] = () => PageAsync(
            desk => desk.Main.ShowPcs(), desk => !desk.Main.Pcs.IsLoading,
            desk => desk.Server.Others.Before = _ => Fail(ApiFailure.Server));
    }

    private static Task Fail(ApiFailure failure) => Task.FromException(new ApiException(failure));

    private static Task<TestDesk> PageAsync(Action<TestDesk> open, Func<TestDesk, bool> isThere, Action<TestDesk>? prepare = null) =>
        SiteScreens.SceneAsync(async desk =>
        {
            prepare?.Invoke(desk);
            open(desk);
            await TestDesk.Until(() => isThere(desk));
        });

    private static Task<TestDesk> OfflinePageAsync(Action<TestDesk> open) => SiteScreens.SceneAsync(async desk =>
    {
        desk.Server.Site.Before = _ => Fail(ApiFailure.Offline);
        await desk.Session.Library.RefreshAsync();
        open(desk);
    });

    private static Task<TestDesk> AddAsync(string query, Action<TestDesk>? prepare = null) => SiteScreens.SceneAsync(async desk =>
    {
        prepare?.Invoke(desk);
        desk.Main.ShowAddGame();
        desk.Main.AddGame.Query = query;
        await desk.Main.AddGame.SearchCommand.RunAsync();
    });

    private static Task<TestDesk> SteamGamesAsync(Func<TestDesk, Task>? then = null) => SiteScreens.SceneAsync(async desk =>
    {
        desk.Main.ShowSteamGames();
        await TestDesk.Until(() => !desk.Main.SteamGames.IsLoading);
        if (then is not null)
        {
            await then(desk);
        }
    });

    private static Task<TestDesk> ContactAsync(Func<TestDesk, Task>? then = null) => SiteScreens.SceneAsync(async desk =>
    {
        desk.Main.ShowContact();
        desk.Main.Contact.Game = desk.Main.Contact.Games.Single(game => game.Text == "Hades");
        await TestDesk.Until(() => !desk.Main.Contact.IsReadingSaves);
        desk.Main.Contact.Message = "The save was sent, but no new achievements show up.";
        if (then is not null)
        {
            await then(desk);
        }
    });

    public static string SaveFile(TestDesk desk, string name = "slot.sav")
    {
        var path = desk.Data.Folder.FilePath(name);
        File.WriteAllBytes(path, "a save"u8.ToArray());
        return path;
    }

    private static Task<TestDesk> ThenAsync(GameTab tab, Func<TestDesk, GameEditViewModel, Task> then) => SiteScreens.SceneAsync(async desk =>
    {
        desk.Main.Library.OpenCard(desk.Main.Library.Cards.Single(card => card.Title == "Hades"));
        await TestDesk.Until(() => !desk.Session.Library.IsReadingGame);
        desk.Main.Library.Sheet.Tab = tab;
        await then(desk, desk.Main.Library.Sheet.Edit);
    });

    private static Task<TestDesk> OfflineAsync(GameTab tab) => ThenAsync(tab, async (desk, _) =>
    {
        desk.Server.Site.Before = _ => Task.FromException(new ApiException(ApiFailure.Offline));
        await desk.Session.Library.RefreshAsync();
    });
}
