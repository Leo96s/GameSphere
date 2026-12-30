using GameSphere_desktop.Localization;
using GameSphere_desktop.Startup;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Updates;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Every state of the version of the app and of opening with the system.</summary>
internal static class UpdateScreens
{
    private static readonly NewVersion New = new("0.2.0", 78 * 1024 * 1024,
        "[pt]\nAs cópias dos mundos do Minecraft demoram menos tempo.\nPodes escolher o tamanho do texto da app.\n"
        + "Corrigido: com dois ecrãs, a janela podia abrir fora da vista.\n[en]\nCopies of Minecraft worlds take less time.\n"
        + "You can choose the size of the text in the app.\nFixed: with two screens, the window could open out of view.");

    public static void AddTo(Dictionary<string, Func<Task<TestDesk>>> all)
    {
        all["version, newest"] = () => PreferencesAsync(null);
        all["version, updated"] = () => PreferencesAsync(null, desk => Updated(desk));
        all["version, checking"] = () => PreferencesAsync(null, desk => desk.Updater.Check = () => new TaskCompletionSource<NewVersion?>().Task);
        all["version, new"] = () => PreferencesAsync(New);
        all["version, downloading"] = () => PreferencesAsync(New, then: DownloadingAsync);
        all["version, waiting"] = () => PreferencesAsync(New, then: WaitingAsync);
        all["version, failed"] = () => PreferencesAsync(New, then: desk => FailAsync(desk, UpdateFailure.Match));
        all["version, search failed"] = () => PreferencesAsync(null, then: async desk =>
        {
            desk.Updater.Check = () => Task.FromException<NewVersion?>(new HttpRequestException("No connection."));
            await desk.Main.Updates.CheckCommand.RunAsync();
        });
        all["startup, off"] = () => PreferencesAsync(null, desk => desk.Autostart.State = AutostartState.Off);
        all["startup, outside"] = () => PreferencesAsync(null, desk => desk.Autostart.State = AutostartState.TurnedOffOutside);
        all["startup, other data"] = () => PreferencesAsync(null, desk => desk.Autostart.State = AutostartState.OtherDataFolder);
        all["startup, refused"] = () => PreferencesAsync(
            null,
            desk => desk.Autostart.State = AutostartState.TurnedOffOutside,
            desk =>
            {
                desk.Autostart.Refuses = true;
                desk.Main.Startup.IsOn = true;
                return Task.CompletedTask;
            });
        all["note, new version"] = () => LibraryAsync(New);
        all["note, updated"] = () => LibraryAsync(null, Updated);
        all["note, downloading"] = () => LibraryAsync(New, then: DownloadingAsync);
        all["note, waiting"] = () => LibraryAsync(New, then: WaitingAsync);
        all["note, failed"] = () => LibraryAsync(New, then: desk => FailAsync(desk, UpdateFailure.Space));
        all["link, new version"] = () => UnlinkedAsync();
        all["link, download failed"] = async () =>
        {
            var desk = await UnlinkedAsync();
            await FailAsync(desk, UpdateFailure.Network);
            return desk;
        };
        all["startup question"] = () => LibraryAsync(null, desk => desk.Autostart.State = AutostartState.Off);
        all["startup question, refused"] = () => LibraryAsync(
            null,
            desk => desk.Autostart.State = AutostartState.Off,
            async desk =>
            {
                desk.Autostart.Refuses = true;
                await desk.Main.ConfirmDialogCommand.RunAsync();
            });
    }

    private static async Task<TestDesk> UnlinkedAsync()
    {
        var desk = new TestDesk(texts: Texts.Shared, isLinked: false);
        desk.Updater.IsInstalled = true;
        desk.Updater.Found = New;
        await desk.StartAsync();
        await TestDesk.Until(() => desk.Main.Updates.Step == UpdateStep.Available);
        return desk;
    }

    private static void Updated(TestDesk desk)
    {
        desk.Updater.Version = "0.2.0";
        desk.State.Settings = desk.State.Settings with { KnownVersion = "0.1.0" };
    }

    private static async Task DownloadingAsync(TestDesk desk)
    {
        desk.Updater.Download = (progress, token) =>
        {
            progress(45);
            return Task.Delay(Timeout.InfiniteTimeSpan, token);
        };
        desk.Main.Updates.UpdateCommand.Execute(null);
        await TestDesk.Until(() => desk.Main.Updates.Ratio > 0);
    }

    private static async Task WaitingAsync(TestDesk desk)
    {
        desk.Programs.Running = [new(1, "/steam/reaper", ["reaper", "SteamLaunch", "AppId=1145360"])];
        desk.Main.Updates.UpdateCommand.Execute(null);
        await TestDesk.Until(() => desk.Main.Updates.IsWaiting);
    }

    private static async Task FailAsync(TestDesk desk, UpdateFailure failure)
    {
        desk.Updater.Download = (_, _) => Task.FromException(new UpdateException(failure));
        await desk.Main.Updates.UpdateCommand.RunAsync();
    }

    private static Task<TestDesk> PreferencesAsync(NewVersion? found, Action<TestDesk>? prepare = null, Func<TestDesk, Task>? then = null) =>
        LibraryAsync(found, prepare, async desk =>
        {
            desk.Main.IsPreferences = true;
            if (then is not null)
            {
                await then(desk);
            }
        });

    // The library of a PC that already searched, with an installed copy.
    private static async Task<TestDesk> LibraryAsync(NewVersion? found, Action<TestDesk>? prepare = null, Func<TestDesk, Task>? then = null)
    {
        var desk = new TestDesk(texts: Texts.Shared);
        desk.With(TestDesk.Game("Hades") with { SteamAppId = 1145360 });
        desk.Updater.IsInstalled = true;
        desk.Updater.Found = found;
        prepare?.Invoke(desk);
        await desk.ImportAsync();
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        // The library was read, and so was the answer about new versions.
        await TestDesk.Until(() => desk.Session.Library is { Library: not null, IsReading: false }
            && (desk.Updater.Check is not null || desk.Main.Updates.Step != UpdateStep.Checking));
        if (then is not null)
        {
            await then(desk);
        }

        return desk;
    }
}
