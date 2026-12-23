using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;
using GameSphere_desktop.ViewModels;
using GameSphere_desktop.Views;
using GameSphere_desktop.Views.Controls;

namespace GameSphere_desktop;

/// <summary>Puts the parts of the app together.</summary>
public partial class App : Application
{
    private IErrorLog? _log;
    private AppSession? _session;
    private MainViewModel? _main;

    /// <summary>How the app was started. Null in a preview, which only needs the styles.</summary>
    internal StartOptions? Options { get; init; }

    internal SingleInstance? Instance { get; init; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (Options is { } options && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            desktop.Exit += (_, _) => _session?.Dispose();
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
        try
        {
            folder = options.OpenFolder();
            _log = new FileErrorLog(folder, TimeProvider.System);
            state = new LocalState(folder, _log);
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

        ShowMain(desktop, options, folder, state, _log);
    }

    private async void ShowMain(
        IClassicDesktopStyleApplicationLifetime desktop, StartOptions options, DataFolder folder, LocalState state, IErrorLog log)
    {
        var clock = TimeProvider.System;
        var window = new MainWindow();
        var system = new WindowDesktop(window);
        var keys = options.HasOwnFolder ? options.KeysOfFolder(folder, log) : KeyStores.Create(folder, log);
        var covers = new CoverCache(folder, HttpHandlers.ForCovers(), clock, log);
        _session = new AppSession(new AppParts
        {
            State = state,
            Places = new SystemPlaces(log),
            Find = GameFinder.CreateDefault(log).FindAsync,
            Connect = (address, openBrowser) =>
                new ServerLink(address, HttpHandlers.ForServer(address), keys, state, openBrowser, clock, log),
            OpenBrowser = system.OpenAsync,
            GetCover = covers.GetAsync,
            Clock = clock,
            Log = log,
            OnUi = OnUi,
        });
        _main = new MainViewModel(_session, Texts.Shared, system, clock, log, OnUi, Environment.MachineName);
        window.DataContext = _main;
        window.CloseRequested += async () => _main.CloseWindow(await DesktopFeatures.HasTrayAsync(log));
        AddTray(desktop, window, _main);
        Instance?.Listen(() => OnUi(window.BringToFront), log);
        window.Show();
        ReadingCells.IsStill = await DesktopFeatures.WantsLessMotionAsync(log);
        await _main.StartAsync();
    }

    private void AddTray(IClassicDesktopStyleApplicationLifetime desktop, MainWindow window, MainViewModel main)
    {
        var texts = Texts.Shared;
        var open = new NativeMenuItem { Command = new Command(window.BringToFront) };
        var search = new NativeMenuItem { Command = main.SearchCommand };
        var site = new NativeMenuItem { Command = main.OpenSiteCommand };
        var quit = new NativeMenuItem
        {
            Command = new Command(() =>
            {
                _session?.Dispose();
                desktop.Shutdown();
            }),
        };
        Translate();
        texts.PropertyChanged += (_, _) => Translate();
        TrayIcon.SetIcons(this,
        [
            new TrayIcon
            {
                Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://GameSphere/Assets/icon.png"))),
                ToolTipText = "GameSphere",
                Command = open.Command,
                Menu = [open, search, site, new NativeMenuItemSeparator(), quit],
            },
        ]);

        void Translate()
        {
            open.Header = texts[TextKey.TrayOpen];
            search.Header = texts[TextKey.FindGames];
            site.Header = texts[TextKey.OpenSite];
            quit.Header = texts[TextKey.Quit];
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
