using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Every screen of the plan, reached as a person would.</summary>
internal static class Screens
{
    private const string LongTitle = "The Witcher 3: Wild Hunt - Complete Edition with every expansion";
    private const string LongFolder = "/run/media/jogos/Biblioteca de jogos antigos/SteamLibrary/steamapps/common/The Witcher 3 Wild Hunt";

    private static readonly Dictionary<string, Func<Task<TestDesk>>> All = new()
    {
        ["link"] = () => LinkAsync(),
        ["link, no name"] = () => LinkAsync(async desk =>
        {
            desk.Link.PcName = "";
            await desk.Link.LinkCommand.RunAsync();
        }),
        ["link, address"] = () => LinkAsync(desk =>
        {
            desk.Link.EditAddressCommand.Execute(null);
            return Task.CompletedTask;
        }),
        ["link, wrong address"] = () => LinkAsync(async desk =>
        {
            desk.Link.EditAddressCommand.Execute(null);
            desk.Link.AddressDraft = "http://games.example.com";
            await desk.Link.SaveAddressCommand.RunAsync();
        }),
        ["link lost"] = async () =>
        {
            var desk = Create().With(TestDesk.Game("Hades"));
            desk.Library.Before = _ => FakeHandler.Error(401);
            return await desk.ImportAsync();
        },
        ["asking"] = () => LinkAsync(desk =>
        {
            desk.Server.AskCode = token => Task.Delay(Timeout.InfiniteTimeSpan, token);
            desk.Link.LinkCommand.Execute(null);
            return Task.CompletedTask;
        }),
        ["code"] = () => LinkAsync(WaitForCodeAsync),
        ["code, no browser"] = () => LinkAsync(async desk =>
        {
            desk.Desktop.HasNoBrowser = true;
            await WaitForCodeAsync(desk);
            await TestDesk.Until(() => desk.Session.BrowserFailed);
        }),
        ["linked"] = () => PairAsync(PairingOutcome.Linked),
        ["no longer valid"] = () => PairAsync(PairingOutcome.NoLongerValid),
        ["expired"] = () => PairAsync(PairingOutcome.Expired),
        ["10 PCs"] = () => PairAsync(PairingOutcome.Limited),
        ["key not saved"] = () => PairAsync(PairingOutcome.KeyNotSaved),
        ["key unreadable"] = async () =>
        {
            var desk = Create();
            desk.Server.OnLoadKey = new KeyStoreException("Locked.");
            await desk.Main.StartAsync();
            return desk;
        },
        ["no connection"] = () => FailAsync(ApiFailure.Offline),
        ["too many requests"] = () => FailAsync(ApiFailure.Limited),
        ["site failed"] = () => FailAsync(ApiFailure.Server),
        ["refused"] = () => FailAsync(ApiFailure.Rejected),
        ["searching"] = async () =>
        {
            var desk = Create(isLinked: false);
            desk.Finder.Hold();
            await desk.Main.StartAsync();
            await desk.Link.LinkCommand.RunAsync();
            desk.Link.FindGamesCommand.Execute(null);
            await TestDesk.Until(() => desk.Finder.Calls.Count == 1);
            desk.Finder.Progress!.Report(new SearchProgress(TestDesk.Home, true, Games(), Games()));
            desk.Finder.Progress.Report(new SearchProgress(TestDesk.Disk, false, [], Games()));
            return desk;
        },
        ["nothing found"] = () => Create().ImportAsync(),
        ["not sent"] = () => ResultAsync(isOffline: true),
        ["result"] = () => ResultAsync(),
        ["result, left out and answered"] = async () =>
        {
            var desk = await ResultAsync();
            desk.Main.FirstImport.ShowsLeftOut = true;
            desk.Doubt("Prey").Options[0].IsPicked = true;
            await desk.Doubts.ConfirmCommand.RunAsync();
            return desk;
        },
        ["result, disk lost"] = async () =>
        {
            var desk = Create(isLinked: false).With(Games());
            desk.Finder.Hold();
            await desk.Main.StartAsync();
            await desk.Link.LinkCommand.RunAsync();
            desk.Link.FindGamesCommand.Execute(null);
            await TestDesk.Until(() => desk.Finder.Calls.Count == 1);
            desk.Places.Connected = [TestDesk.Home];
            desk.Finder.Finish();
            await TestDesk.Until(() => desk.Session.Work == SessionWork.None);
            return desk;
        },
        ["library"] = LibraryAsync,
        ["library, to confirm"] = async () =>
        {
            var desk = await LibraryAsync();
            desk.Main.Library.ShowPc(desk.Main.Library.Games.First(game => game.IsToConfirm));
            return desk;
        },
        ["library, not sent"] = async () =>
        {
            var desk = await ResultAsync(isOffline: true);
            desk.Main.FirstImport.OpenAppCommand.Execute(null);
            return desk;
        },
        ["library, searching"] = async () =>
        {
            var desk = await LibraryAsync();
            desk.Finder.Hold();
            desk.Main.Library.SearchCommand.Execute(null);
            await TestDesk.Until(() => desk.Finder.Calls.Count == 2);
            return desk;
        },
        ["library, empty"] = async () =>
        {
            var desk = Create();
            await desk.StartAsync();
            // The buttons are shown once the library was read.
            await TestDesk.Until(() => desk.Session.Library is { Library: not null, IsReading: false });
            return desk;
        },
        ["library, confirming"] = async () =>
        {
            var desk = await LibraryAsync();
            desk.Main.Library.ConfirmCommand.Execute(null);
            return desk;
        },
        ["preferences"] = () => PreferencesAsync(),
        ["preferences, not unlinked"] = () => PreferencesAsync(async desk =>
        {
            desk.Server.OnUnlink = new ApiException(ApiFailure.Offline);
            desk.Main.Preferences.UnlinkCommand.Execute(null);
            await desk.Main.ConfirmDialogCommand.RunAsync();
        }),
        ["unlink question"] = () => PreferencesAsync(desk =>
        {
            desk.Main.Preferences.UnlinkCommand.Execute(null);
            return Task.CompletedTask;
        }),
        ["tray notice"] = async () =>
        {
            var desk = await LibraryAsync();
            desk.Main.CloseWindow(hasTray: true);
            return desk;
        },
        ["problem and message"] = async () =>
        {
            var desk = await LibraryAsync();
            desk.Session.Report(SessionProblem.Storage);
            desk.Desktop.HasNoBrowser = true;
            await desk.Main.OpenSiteCommand.RunAsync();
            return desk;
        },
    };

    static Screens()
    {
        RocketLeagueScreens.AddTo(All);
        BackgroundScreens.AddTo(All);
        SiteScreens.AddTo(All);
        StoreScreens.AddTo(All);
        EditScreens.AddTo(All);
        CopyScreens.AddTo(All);
        UpdateScreens.AddTo(All);
    }

    public static IEnumerable<string> Names => All.Keys;

    public static Task<TestDesk> OpenAsync(string name) => All[name]();

    public static Task<TestDesk> LibraryAsync() => OpenAppAsync(ResultAsync());

    private static TestDesk Create(bool isLinked = true, Action<LocalState>? prepare = null) => new(texts: Texts.Shared, isLinked: isLinked, prepare: prepare);

    private static FoundGame[] Games() =>
    [
        TestDesk.Game("Hades"),
        new FoundGame(LongTitle, GameStore.Folder, LongFolder, null, null, false),
        TestDesk.Game("Celeste", 12_345, GameStore.Epic),
    ];

    private static async Task<TestDesk> LinkAsync(Func<TestDesk, Task>? then = null)
    {
        var desk = await Create(isLinked: false).StartAsync();
        if (then is not null)
        {
            await then(desk);
        }

        return desk;
    }

    private static async Task WaitForCodeAsync(TestDesk desk)
    {
        desk.Server.Pair = async token =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return PairingOutcome.Linked;
        };
        desk.Link.LinkCommand.Execute(null);
        await TestDesk.Until(() => desk.Link.Step == LinkStep.Waiting);
    }

    private static Task<TestDesk> PairAsync(PairingOutcome outcome) => LinkAsync(async desk =>
    {
        desk.Server.Pair = _ => Task.FromResult(outcome);
        await desk.Link.LinkCommand.RunAsync();
    });

    private static Task<TestDesk> FailAsync(ApiFailure failure) => LinkAsync(async desk =>
    {
        desk.Server.AskCode = _ => throw new ApiException(failure);
        await desk.Link.LinkCommand.RunAsync();
    });

    private static async Task<TestDesk> ResultAsync(bool isOffline = false)
    {
        var desk = Create(prepare: state => state.Settings = state.Settings with { Folders = [LongFolder] })
            .With(Games()).WithTwoNamed("Prey", 2017, 2006).WithDoubt(LongTitle + " II").WithTwoNamed("Skipped", 2001, 2002);
        desk.Library.Owned["Hades"] = 7;
        desk.Finder.LeftOut.AddRange(["Wallpaper Engine", "Proton 9.0", "Steam Linux Runtime", "Epic Online Services"]);
        if (isOffline)
        {
            desk.Library.Before = _ => TestDesk.Offline();
            return await desk.ImportAsync();
        }

        await desk.ImportAsync();
        desk.Doubt("Skipped").Options[^1].IsPicked = true;
        await desk.Doubts.ConfirmCommand.RunAsync();
        return desk;
    }

    private static async Task<TestDesk> OpenAppAsync(Task<TestDesk> result)
    {
        var desk = await result;
        desk.Main.FirstImport.OpenAppCommand.Execute(null);
        return desk;
    }

    private static async Task<TestDesk> PreferencesAsync(Func<TestDesk, Task>? then = null)
    {
        var desk = await LibraryAsync();
        desk.Main.IsPreferences = true;
        if (then is not null)
        {
            await then(desk);
        }

        return desk;
    }
}
