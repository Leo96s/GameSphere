using GameSphere_desktop.Localization;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Every screen and state of the work in the background.</summary>
internal static class BackgroundScreens
{
    public static void AddTo(Dictionary<string, Func<Task<TestDesk>>> all)
    {
        all["games, background"] = () => SceneAsync();
        all["games, playing"] = () => SceneAsync(async desk =>
        {
            await desk.PlayAsync("Hades");
            desk.Select("Hades");
        });
        all["games, checking"] = () => SceneAsync(async desk =>
        {
            await desk.PlayAsync("Hades");
            desk.Clock.Advance(TimeSpan.FromSeconds(1));
            await desk.CloseGamesAsync();
            desk.Select("Hades");
        });
        all["games, to choose"] = () => SelectAsync("Dave the Diver");
        all["games, refused"] = () => SelectAsync("Elden Ring");
        all["games, removed on the site"] = () => SceneAsync(
            desk =>
            {
                desk.Select("Elden Ring");
                return Task.CompletedTask;
            },
            games => [.. games.Select(game => game.Title == "Elden Ring" ? game with { SaveRefusal = "game_not_found" } : game)]);
        all["games, hours refused"] = () => SceneAsync(
            desk =>
            {
                desk.Select("Hades");
                return Task.CompletedTask;
            },
            games => [.. games.Select(game => game.Title == "Hades" ? game with { SessionRefusal = "session_invalid" } : game)]);
        all["held, not in the library"] = () => SceneAsync(
            async desk =>
            {
                desk.Queue("Portal 2", 45);
                desk.Outbox.Hold();
                desk.Session.Background.Resume();
                desk.Main.Library.NoteCommand.Execute(null);
                await desk.Main.Library.Held!.SendCommand.RunAsync();
            },
            games => [.. games.Select(game => game.Title == "Portal 2"
                ? game with { GameId = null, Status = LocalGameStatus.ToConfirm }
                : game)]);
        all["games, unchanged"] = () => SelectAsync("Stardew Valley");
        all["games, no saves"] = () => SelectAsync("Celeste");
        all["games, not played"] = () => SelectAsync("Portal 2");
        all["games, queued, no connection"] = () => SceneAsync(async desk =>
        {
            desk.Server.Send = () => Task.FromResult(new SendSummary(ApiFailure.Offline));
            desk.Queue("Stardew Valley", 48);
            desk.QueueSave("Stardew Valley");
            await desk.Session.Background.SendAsync();
            desk.Select("Stardew Valley");
        });
        all["games, paused"] = () => SceneAsync(desk =>
        {
            desk.Main.TogglePauseCommand.Execute(null);
            return Task.CompletedTask;
        });
        all["games, held"] = () => HeldAsync(open: false);
        all["question"] = () => AskAsync("Dave the Diver");
        all["question, same names"] = () => AskAsync("The Last of Us Part I");
        all["question, long names"] = () => AskAsync(BackgroundScene.Long);
        all["question, several"] = () => SceneAsync(desk =>
        {
            desk.Main.ChooseSavesCommand.Execute(null);
            return Task.CompletedTask;
        });
        all["question, change"] = () => AskAsync("Stardew Valley");
        all["question, nothing seen"] = () => AskAsync("Portal 2");
        all["question, no connection"] = () => SceneAsync(async desk =>
        {
            desk.Server.Send = () => Task.FromResult(new SendSummary(ApiFailure.Offline));
            desk.Queue("Stardew Valley", 48);
            await desk.Session.Background.SendAsync();
            Ask(desk, "Dave the Diver");
        });
        all["question, chosen"] = () => SceneAsync(async desk =>
        {
            Ask(desk, "Dave the Diver");
            desk.Desktop.File = desk.Find("Hades").SaveChoice!.Path;
            await desk.Main.Library.Question!.PickOtherCommand.RunAsync();
        });
        all["question, unreadable"] = () => SceneAsync(async desk =>
        {
            Ask(desk, "Dave the Diver");
            var question = desk.Main.Library.Question!;
            question.Likely[0].IsPicked = true;
            File.Delete(question.Likely[0].Path!);
            await question.AnswerCommand.RunAsync();
        });
        all["held"] = () => HeldAsync();
        all["held, delete"] = () => HeldAsync(then: held =>
        {
            held.DeleteCommand.Execute(null);
            return Task.CompletedTask;
        });
        all["held, sending"] = () => HeldAsync(async held =>
        {
            held.SendCommand.Execute(null);
            await Task.CompletedTask;
        }, desk => desk.Server.Send = () => new TaskCompletionSource<SendSummary>().Task);
        all["held, no connection"] = () => HeldAsync(
            held => held.SendCommand.RunAsync(), desk => desk.Server.Send = () => Task.FromResult(new SendSummary(ApiFailure.Offline)));
        all["held, partly refused"] = () => HeldAsync(
            held => held.SendCommand.RunAsync(),
            desk => desk.Server.Send = () =>
            {
                desk.Outbox.DropHeld();
                foreach (var session in desk.Outbox.Sessions)
                {
                    desk.Outbox.DropSession(session.Key);
                }

                foreach (var save in desk.Outbox.Saves)
                {
                    desk.Outbox.DropSave(save.Id);
                }

                return Task.FromResult(new SendSummary());
            });
        all["held, deleted"] = () => HeldAsync(then: held =>
        {
            held.DeleteCommand.Execute(null);
            return Task.CompletedTask;
        }, confirm: true);
        all["unlink, waiting"] = () => SceneAsync(desk =>
        {
            desk.Queue("Stardew Valley", 125);
            desk.QueueSave("Stardew Valley");
            desk.QueueSave("Hades");
            desk.Main.IsPreferences = true;
            desk.Main.Preferences.UnlinkCommand.Execute(null);
            return Task.CompletedTask;
        });
        all["preferences, notices off"] = () => SceneAsync(async desk =>
        {
            desk.Main.IsPreferences = true;
            desk.Main.Preferences.NoticesOff = true;
            await TestDesk.Until(() => desk.Session.Settings.NoticesOff);
        });
    }

    private static async Task<TestDesk> SceneAsync(
        Func<TestDesk, Task>? then = null,
        Func<IReadOnlyList<LocalGame>, IReadOnlyList<LocalGame>>? change = null)
    {
        var desk = await BackgroundScene.OpenAsync(Texts.Shared, change);
        // Until it is read, the page of a game of this PC does not know the way back to the game.
        await TestDesk.Until(() => desk.Session.Library.Library is not null);
        if (then is not null)
        {
            await then(desk);
        }

        return desk;
    }

    private static Task<TestDesk> SelectAsync(string title) => SceneAsync(desk =>
    {
        desk.Select(title);
        return Task.CompletedTask;
    });

    private static void Ask(TestDesk desk, string title)
    {
        desk.Select(title);
        desk.Main.Library.Detail.ChangeSaveCommand.Execute(null);
    }

    private static Task<TestDesk> AskAsync(string title) => SceneAsync(desk =>
    {
        Ask(desk, title);
        return Task.CompletedTask;
    });

    private static Task<TestDesk> HeldAsync(
        Func<HeldViewModel, Task>? then = null, Action<TestDesk>? prepare = null, bool open = true, bool confirm = false) =>
        SceneAsync(async desk =>
        {
            desk.Queue("Dave the Diver", 80);
            desk.QueueSave("Dave the Diver");
            desk.Queue("The Last of Us Part I", 45);
            desk.Queue("Elden Ring", 126);
            desk.QueueSave("Elden Ring");
            desk.Outbox.Hold();
            // Tells the screens that the queue changed.
            desk.Session.Background.Resume();
            if (!open)
            {
                return;
            }

            desk.Main.Library.NoteCommand.Execute(null);
            prepare?.Invoke(desk);
            if (then is not null)
            {
                await then(desk.Main.Library.Held!);
            }

            if (confirm)
            {
                await desk.Main.ConfirmDialogCommand.RunAsync();
            }
        });
}
