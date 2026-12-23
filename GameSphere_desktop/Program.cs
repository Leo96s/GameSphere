using Avalonia;
using Avalonia.Controls;

namespace GameSphere_desktop;

internal static class Program
{
    [STAThread]
    public static int Main(string[] arguments)
    {
        var options = StartOptions.Read(arguments);
        using var instance = SingleInstance.TryTake(options.InstanceName);
        if (instance is null)
        {
            return SingleInstance.AskToShow(options.InstanceName) ? 0 : 1;
        }

        return AppBuilder.Configure(() => new App { Options = options, Instance = instance })
            .UsePlatformDetect()
            .StartWithClassicDesktopLifetime(arguments, ShutdownMode.OnExplicitShutdown);
    }
}
