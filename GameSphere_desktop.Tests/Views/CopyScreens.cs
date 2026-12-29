using GameSphere_desktop.Copies;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Every screen and state of Minecraft and of the full copies.</summary>
internal static class CopyScreens
{
    public static void AddTo(Dictionary<string, Func<Task<TestDesk>>> all)
    {
        all["minecraft"] = () => SceneAsync(async desk => await desk.ShowMinecraftAsync());
        all["minecraft, no worlds"] = () => SceneAsync(async desk => await desk.ShowMinecraftAsync(), hasWorlds: false);
        all["minecraft, copying"] = () => SceneAsync(async desk =>
        {
            await HoldWorldAsync(desk);
            await desk.ShowMinecraftAsync();
        });
        all["minecraft, no connection"] = () => SceneAsync(async desk =>
        {
            desk.Server.Send = () => Task.FromResult(new SendSummary(ApiFailure.Offline));
            desk.Queue("Stardew Valley", 48);
            await desk.Session.Background.SendAsync();
            await desk.ShowMinecraftAsync();
        });
        all["minecraft, copy stopped"] = () => SceneAsync(async desk =>
        {
            await HoldWorldAsync(desk);
            desk.Session.Copies.Cancel(desk.Copied(CopyScene.Mill).Game);
            desk.CopyDisk.Set();
            await desk.Session.Copies.Idle;
            await desk.ShowMinecraftAsync();
        });
        all["minecraft, no space"] = () => SceneAsync(async desk =>
        {
            await NoSpaceAsync(desk);
            await desk.ShowMinecraftAsync();
        });
        all["minecraft, asking"] = () => SceneAsync(async desk => await desk.ShowMinecraftAsync(), players: true);

        all["copies"] = () => SceneAsync(async desk => await desk.ShowCopiesAsync(CopyScene.Mill));
        all["copies, none"] = () => SceneAsync(async desk =>
        {
            var page = await desk.ShowCopiesAsync(CopyScene.Lighthouse);
            var only = desk.Copied(CopyScene.Lighthouse).Copies[0].Copy.Id;
            await desk.Session.Copies.DeleteAsync(only);
            await TestDesk.Until(() => page.HasNoRows);
        });
        all["copies, saving"] = () => SceneAsync(async desk =>
        {
            var page = await desk.ShowCopiesAsync(CopyScene.Mill);
            desk.Desktop.Destination = desk.Data.Folder.FilePath("kept.zip");
            await desk.HoldCopyAsync(() => page.Rows[0].SaveCommand.Execute(null), () => page.IsSaving);
        });
        all["copies, not saved"] = () => SceneAsync(async desk =>
        {
            var page = await desk.ShowCopiesAsync(CopyScene.Mill);
            desk.Desktop.Destination = desk.Data.Folder.FilePath("kept.zip");
            desk.CopySpace = 0;
            await page.Rows[0].SaveCommand.RunAsync();
        });
        all["copies, file missing"] = () => SceneAsync(async desk =>
        {
            var oldest = desk.Copied(CopyScene.Mill).Copies[^1].Copy;
            File.Delete(Path.Combine(oldest.Folder, oldest.FileName));
            await desk.ShowCopiesAsync(CopyScene.Mill);
        });

        all["delete copy"] = () => SceneAsync(desk => AskAsync(desk, CopyScene.Mill));
        all["delete copy, only one of a lost world"] = () => SceneAsync(desk => AskAsync(desk, CopyScene.First));
        all["delete copy, deleting"] = () => SceneAsync(async desk =>
        {
            desk.Main.Library.CopiesPage.Delete = _ => new TaskCompletionSource<bool>().Task;
            await AskAsync(desk, CopyScene.Mill);
            desk.Main.ConfirmDialogCommand.Execute(null);
        });
        all["delete copy, failed"] = () => SceneAsync(async desk =>
        {
            desk.Main.Library.CopiesPage.Delete = _ => Task.FromResult(false);
            await AskAsync(desk, CopyScene.Mill);
            await desk.Main.ConfirmDialogCommand.RunAsync();
        });

        all["player"] = () => PlayerAsync();
        all["player, no connection"] = () => PlayerAsync(async desk =>
        {
            desk.Server.Send = () => Task.FromResult(new SendSummary(ApiFailure.Offline));
            desk.Queue("Stardew Valley", 48);
            await desk.Session.Background.SendAsync();
        });
        all["player, storing"] = () => PlayerAsync(desk =>
        {
            var question = desk.Main.Library.PlayerAsked!;
            question.Answer = (_, _) => new TaskCompletionSource<GameSphere_desktop.Tracking.PlayerAnswer>().Task;
            question.Options[0].IsPicked = true;
            question.AnswerCommand.Execute(null);
            return Task.CompletedTask;
        });
        all["player, unreadable"] = () => PlayerAsync(async desk =>
        {
            var question = desk.Main.Library.PlayerAsked!;
            question.Options[0].IsPicked = true;
            File.Delete(desk.Kept(GameSphere_desktop.Discovery.MinecraftSource.Title).PlayerQuestions![0].Candidates[0].File);
            await question.AnswerCommand.RunAsync();
        });

        all["big save"] = () => SceneAsync(desk => desk.ShowBigAsync(2));
        all["two big saves"] = () => SceneAsync(async desk =>
        {
            await desk.ShowBigAsync(2);
            var game = desk.Kept(CopyScene.Big);
            var other = desk.Data.Folder.FilePath(Path.Combine("slot9", "another-save-with-quite-a-long-name.sav"));
            Directory.CreateDirectory(Path.GetDirectoryName(other)!);
            File.WriteAllText(other, "other");
            desk.Session.Copies.Request(CopyRequest.OfSave(game.Id, game.Title, other));
            await desk.Session.Copies.Retry();
            await TestDesk.Until(() => desk.Main.Library.Detail.CopiesTitle == "3 cópias");
            desk.Main.Library.Detail.SeeCopiesCommand.Execute(null);
        });
        all["big save, no copies"] = () => SceneAsync(desk => desk.ShowBigAsync(0));
        all["big save, copying"] = () => SceneAsync(async desk =>
        {
            await desk.ShowBigAsync(1);
            var game = desk.Kept(CopyScene.Big);
            await desk.HoldCopyAsync(
                () =>
                {
                    desk.Session.Copies.Request(CopyRequest.OfSave(game.Id, game.Title, game.SaveChoice!.Path!));
                    _ = desk.Session.Copies.Retry();
                },
                () => desk.Session.Copies.Progress is not null);
        });
        all["big save, copy failed"] = () => SceneAsync(async desk =>
        {
            await desk.ShowBigAsync(1);
            var game = desk.Kept(CopyScene.Big);
            desk.Session.Copies.Request(
                CopyRequest.OfSave(game.Id, game.Title, desk.Data.Folder.FilePath(Path.Combine("unplugged", "gone", "save"))));
            await desk.Session.Copies.Retry();
        });

        all["copy settings"] = () => SceneAsync(PreferencesAsync);
        all["copy settings, no copies"] = () => SceneAsync(PreferencesAsync, hasWorlds: false);
        all["copy settings, full"] = () => SceneAsync(async desk =>
        {
            await NoSpaceAsync(desk);
            await PreferencesAsync(desk);
        });
        all["copy settings, measuring"] = () => SceneAsync(async desk =>
        {
            desk.Main.Preferences.Copies.Measure = () => new TaskCompletionSource<long>().Task;
            await PreferencesAsync(desk, isHeld: true);
        });
        all["copy settings, folder gone"] = () => SceneAsync(async desk =>
        {
            var folder = Directory.CreateDirectory(desk.Data.Folder.FilePath(Path.Combine("temporary-disk", "copias"))).FullName;
            await desk.Session.SetCopiesFolderAsync(folder);
            Directory.Delete(folder);
            await PreferencesAsync(desk);
        });
    }

    private static async Task<TestDesk> SceneAsync(Func<TestDesk, Task> then, bool hasWorlds = true, bool players = false)
    {
        var desk = await CopyScene.OpenAsync(Texts.Shared, hasWorlds, players);
        await then(desk);
        return desk;
    }

    private static Task<TestDesk> PlayerAsync(Func<TestDesk, Task>? then = null) => SceneAsync(
        async desk =>
        {
            var page = await desk.ShowMinecraftAsync();
            page.AnswerCommand.Execute(null);
            if (then is not null)
            {
                await then(desk);
            }
        },
        players: true);

    // The one that is the newest of the world.
    private static async Task AskAsync(TestDesk desk, string world)
    {
        var page = await desk.ShowCopiesAsync(world);
        page.Rows[0].DeleteCommand.Execute(null);
    }

    private static async Task HoldWorldAsync(TestDesk desk)
    {
        var worlds = await desk.Session.MinecraftWorldsAsync();
        var mill = worlds.Single(world => world.Name == CopyScene.Mill);
        await desk.HoldCopyAsync(() => _ = desk.CopyAsync(mill), () => desk.Session.Copies.Progress is not null);
    }

    private static async Task NoSpaceAsync(TestDesk desk)
    {
        desk.CopySpace = 0;
        var worlds = await desk.Session.MinecraftWorldsAsync();
        await desk.CopyAsync(worlds.Single(world => world.Name == CopyScene.Mill));
    }

    /// <param name="isHeld">The measure never ends, so it is not waited for.</param>
    private static async Task PreferencesAsync(TestDesk desk, bool isHeld)
    {
        desk.Main.IsPreferences = true;
        if (!isHeld)
        {
            await TestDesk.Until(() => !desk.Main.Preferences.Copies.IsMeasuring);
        }
    }

    private static Task PreferencesAsync(TestDesk desk) => PreferencesAsync(desk, isHeld: false);
}
