using Avalonia;
using Avalonia.Controls;
using GameSphere_desktop.Startup;
using GameSphere_desktop.Updates;
using Velopack;

namespace GameSphere_desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] arguments)
    {
        // Before anything else: the installer and the updater run the app to call these.
        var package = VelopackApp.Build().SetAutoApplyOnStartup(false);
        if (OperatingSystem.IsLinux())
        {
            var folder = PrivatePackages.Folder(
                Environment.GetEnvironmentVariable("XDG_CACHE_HOME"),
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
                    "GameSphere"));
            package.SetLocator(new PrivateLinuxLocator(PrivatePackages.Open(folder, log: null)));
        }

        if (OperatingSystem.IsWindows())
        {
            // Uninstalling takes the entry that opens the app with the system.
            package.OnBeforeUninstallFastCallback(_ =>
            {
                if (OperatingSystem.IsWindows())
                {
                    new RunRegistry().DeleteCommand();
                }
            });
        }

        package.Run();
        var options = StartOptions.Read(arguments);
        using var instance = SingleInstance.TryTake(options.InstanceName);
        if (instance is null)
        {
            // Opened with the system while already open: the window stays as it is.
            return options.IsBackground || SingleInstance.AskToShow(options.InstanceName) ? 0 : 1;
        }

        return AppBuilder.Configure(() => new App { Options = options, Instance = instance })
            .UsePlatformDetect()
            // Drawn by the processor, so that the app leaves the graphics card to the game.
            .With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] })
            .StartWithClassicDesktopLifetime(arguments, ShutdownMode.OnExplicitShutdown);
    }
}
