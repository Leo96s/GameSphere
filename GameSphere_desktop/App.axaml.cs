using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Notices;
using GameSphere_desktop.Records;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Startup;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tracking;
using GameSphere_desktop.Updates;
using GameSphere_desktop.ViewModels;
using GameSphere_desktop.Views;
using GameSphere_desktop.Views.Controls;
using Tmds.DBus.Protocol;
using Velopack.Locators;

namespace GameSphere_desktop;

/// <summary>Puts the parts of the app together.</summary>
public partial class App : Application
{
    private IErrorLog? _log;
    private AppSession? _session;
    private MainViewModel? _main;
    private NoticeBoard? _notices;
    private MemoryTidy? _tidy;
    private ServerWake? _wake;
    // Long enough for what the start reads, and for the views of a closed window to be let go.
    private static readonly TimeSpan AfterStart = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan AfterClose = TimeSpan.FromSeconds(5);

    /// <summary>How the app was started. Null in a preview, which only needs the styles.</summary>
    internal StartOptions? Options { get; init; }

    internal SingleInstance? Instance { get; init; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (Options is { } options && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.Exit += (_, _) =>
            {
                _tidy?.Dispose();
                _wake?.Dispose();
                _notices?.Dispose();
                _main?.Updates.Dispose();
                _session?.Dispose();
            };
            Dispatcher.UIThread.UnhandledException += (_, error) =>
            {
                Note("Window", error.Exception);
                _session?.Report(SessionProblem.Unexpected);
                error.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (_, error) => Note("App", error.ExceptionObject as Exception);
            TaskScheduler.UnobservedTaskException += (_, error) => Note("Task", error.Exception);
            Texts.Shared.Language = Texts.Choose(CultureInfo.CurrentUICulture.Name);
            Start(desktop, options);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void OnUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }

    private void Start(IClassicDesktopStyleApplicationLifetime desktop, StartOptions options)
    {
        DataFolder folder;
        LocalState state;
        Outbox outbox;
        IMinecraftFolders minecraft;
        CopyService copies;
        try
        {
            folder = options.OpenFolder();
            _log = new FileErrorLog(folder, TimeProvider.System);
            state = new LocalState(folder, _log);
            // Before the rest, so that the server starts to wake while this PC reads.
            WakeServer(state, _log);
            outbox = new Outbox(folder, _log);
            minecraft = MinecraftFolders.ForThisPc(_log);
            // Here, so that an index that cannot be read is told and never taken for an empty one.
            copies = new CopyService(folder, state, minecraft, TimeProvider.System, _log, OnUi);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Note("Start", exception);
            var failed = new StartFailedWindow(options.FolderPath);
            failed.Retried += () =>
            {
                failed.Close();
                Start(desktop, options);
            };
            failed.Quitted += () => desktop.Shutdown(1);
            failed.Show();
            return;
        }

        if (state.Settings.Language is { } language)
        {
            Texts.Shared.Language = Texts.Choose(language);
        }

        ShowMain(desktop, options, folder, state, outbox, minecraft, copies, _log);
    }

    private void WakeServer(LocalState state, IErrorLog log)
    {
        _wake?.Dispose();
        var wake = _wake = new ServerWake(
            () => state.Settings.Address, HttpHandlers.ForServer, SystemNetwork.IsConnected, TimeProvider.System, log);
        _ = Task.Run(wake.WarmUpAsync);
        NetworkChange.NetworkAvailabilityChanged += (_, _) => wake.NetworkChanged();
        NetworkChange.NetworkAddressChanged += (_, _) => wake.NetworkChanged();
    }

    private async void ShowMain(
        IClassicDesktopStyleApplicationLifetime desktop, StartOptions options, DataFolder folder, LocalState state, Outbox outbox,
        IMinecraftFolders minecraft, CopyService copies, IErrorLog log)
    {
        var clock = TimeProvider.System;
        // Made only when it is needed, and let go when it is closed.
        var windows = new WindowKeeper(() => _main!, () => DesktopFeatures.HasTrayAsync(log));
        // The same for "Quit" in the tray and for an update.
        void Quit()
        {
            _session?.Dispose();
            desktop.Shutdown();
        }

        var system = new WindowDesktop(windows, Quit);
        // Set when the app started, which only an installed copy has.
        var locator = VelopackLocator.Current;
        var updater = new VelopackUpdater(VelopackUpdater.SourceFor(VelopackUpdater.BuiltSource), locator, log);
        var keys = options.HasOwnFolder ? options.KeysOfFolder(folder, log) : KeyStores.Create(folder, log);
        var covers = new CoverCache(folder, HttpHandlers.ForCovers(), clock, log);
        var icons = new CoverCache(folder, HttpHandlers.ForCovers(), clock, log, "icons", "shared.akamai.steamstatic.com");
        var places = new SystemPlaces(log);
        _session = new AppSession(new AppParts
        {
            State = state,
            Outbox = outbox,
            Programs = new SystemPrograms(),
            Records = RecordFolders.Current(),
            Heroic = new HeroicSession(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), clock, log),
            Epic = new EpicPlayTimeClient(HttpHandlers.ForEpic(), clock),
            RocketLeagueBackups = folder.FilePath("rocket-league"),
            SaveFolders = new SystemSaveFolders(places, () => state.Settings.Folders, UserFolders.Current(), log),
            Places = places,
            Minecraft = minecraft,
            Copies = copies,
            Find = GameFinder.CreateDefault(log).FindAsync,
            Connect = (address, openBrowser) =>
                new ServerLink(address, HttpHandlers.ForServer(address), keys, state, outbox, openBrowser, clock, log, _wake),
            OpenBrowser = system.OpenAsync,
            GetCover = covers.GetAsync,
            GetIcon = icons.GetAsync,
            // Both, even when the first fails.
            ClearImages = () => covers.Clear() & icons.Clear(),
            Cache = new LibraryCache(folder, log),
            Updater = updater,
            Autostart = Autostarts.ForThisPc(updater.IsInstalled ? locator.RootAppDir : null, options.HasOwnFolder),
            RestartArguments = options.RestartArguments,
            Wake = _wake,
            Clock = clock,
            Log = log,
            OnUi = OnUi,
        });
        _main = new MainViewModel(_session, Texts.Shared, system, clock, log, OnUi, Environment.MachineName);
        INotifier notifier = OperatingSystem.IsWindows()
            ? new WindowNotifier(Texts.Shared, clock, notice =>
            {
                windows.Show();
                _main.OpenNotice(notice);
            }, _session.GetIconAsync)
            : new LinuxNotifier(
                DBusAddress.Session, log,
                // Beside the images of Steam, so that unlinking deletes them too.
                picture: new NoticePictures(folder.FilePath("icons"), _session.GetIconAsync, log).FileAsync);
        _notices = NoticeBoard.Follow(_session, Texts.Shared, clock, notifier, log, OnUi);
        AddTray(windows, _main, Quit);
        Instance?.Listen(() => OnUi(windows.Show), log);
        _tidy = new MemoryTidy(clock, MemoryTidy.Clean);
        windows.Made += _ => _tidy.Cancel();
        windows.Released += () => _tidy.Ask(AfterClose);
        if (!options.IsBackground)
        {
            windows.Show();
        }

        ReadingCells.IsStill = await DesktopFeatures.WantsLessMotionAsync(log);
        var hiding = options.IsBackground ? StayInTrayAsync(windows, log, clock) : Task.CompletedTask;
        await _main.StartAsync(options.IsBackground);
        _tidy.Ask(AfterStart);
        await hiding;
    }

    // Without a tray, the app opened with the system has its window minimised, so that it can be reached.
    private static async Task StayInTrayAsync(WindowKeeper windows, IErrorLog log, TimeProvider clock)
    {
        if (!await DesktopFeatures.TrayArrivesAsync(log, clock))
        {
            windows.ShowMinimised();
        }
    }

    private void AddTray(WindowKeeper windows, MainViewModel main, Action leave)
    {
        var open = new Command(windows.Show);
        var saves = new Command(() =>
        {
            windows.Show();
            main.ChooseSavesCommand.Execute(null);
        });
        var quit = new Command(leave);
        var update = new Command(() =>
        {
            windows.Show();
            main.UpdateFromTrayCommand.Execute(null);
        });
        var seeUpdate = new Command(() =>
        {
            windows.Show();
            main.ShowVersionCommand.Execute(null);
        });
        var menu = new NativeMenu();
        IReadOnlyList<TrayEntry> shown = [];
        Fill();
        main.PropertyChanged += (_, change) =>
        {
            if (change.PropertyName == nameof(MainViewModel.TrayEntries))
            {
                Fill();
            }
        };
        TrayIcon.SetIcons(this,
        [
            new TrayIcon
            {
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://GameSphere/Assets/icon.png"))),
                ToolTipText = "GameSphere",
                Command = open,
                Menu = menu,
            },
        ]);

        void Fill()
        {
            var entries = main.TrayEntries;
            if (entries.SequenceEqual(shown))
            {
                return;
            }

            shown = entries;
            menu.Items.Clear();
            foreach (var entry in entries)
            {
                menu.Items.Add(entry.Action switch
                {
                    TrayAction.Separator => new NativeMenuItemSeparator(),
                    TrayAction.Status => new NativeMenuItem(entry.Text) { IsEnabled = false },
                    _ => new NativeMenuItem(entry.Text)
                    {
                        Command = entry.Action switch
                        {
                            TrayAction.ChooseSaves => saves,
                            TrayAction.Open => open,
                            TrayAction.Search => main.SearchCommand,
                            TrayAction.Site => main.OpenSiteCommand,
                            TrayAction.Pause => main.TogglePauseCommand,
                            TrayAction.Update => update,
                            TrayAction.SeeUpdate => seeUpdate,
                            _ => quit,
                        },
                    },
                });
            }
        }
    }

    private void Note(string where, Exception? error)
    {
        if (error is null)
        {
            return;
        }

        if (_log is null)
        {
            // Without the folder there is nowhere to write the log.
            Trace.WriteLine($"{where} {error.GetType().FullName}");
            return;
        }

        _log.Write(where, error);
    }
}
