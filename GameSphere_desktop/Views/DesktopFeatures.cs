using System.Runtime.InteropServices;
using Avalonia.Controls;
using Tmds.DBus.Protocol;

namespace GameSphere_desktop.Views;

/// <summary>What the desktop of this PC has and prefers.</summary>
internal static class DesktopFeatures
{
    private const string TrayService = "org.kde.StatusNotifierWatcher";
    private const string PortalService = "org.freedesktop.portal.Desktop";
    private const uint GetClientAreaAnimation = 0x1042;
    private static readonly TimeSpan AnswerLimit = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan TrayWait = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan BetweenTrayLooks = TimeSpan.FromSeconds(2);

    /// <summary>Windows always has a tray. On Linux it depends on the desktop, and it can start later.</summary>
    public static async Task<bool> HasTrayAsync(IErrorLog log) => !OperatingSystem.IsLinux()
        || await AskAsync(log, "Desktop.Tray", async bus => (await bus.ListServicesAsync()).Contains(TrayService));

    /// <summary>
    /// Opened with the system, the window is not shown. The tray can appear some time after login; without one, the window
    /// is opened minimised, so that the app can still be reached.
    /// </summary>
    public static async Task StayInTrayAsync(Window window, IErrorLog log, TimeProvider clock)
    {
        var since = clock.GetTimestamp();
        while (!await HasTrayAsync(log))
        {
            if (clock.GetElapsedTime(since) >= TrayWait)
            {
                // Unless it was opened meanwhile.
                if (!window.IsVisible)
                {
                    window.WindowState = WindowState.Minimized;
                    window.Show();
                }

                return;
            }

            await Task.Delay(BetweenTrayLooks, clock);
        }
    }

    public static async Task<bool> WantsLessMotionAsync(IErrorLog log)
    {
        if (OperatingSystem.IsWindows())
        {
            return SystemParametersInfo(GetClientAreaAnimation, 0, out var isAnimated, 0) && isAnimated == 0;
        }

        return OperatingSystem.IsLinux() && await AskAsync(log, "Desktop.Motion", async bus =>
            !await bus.CallMethodAsync(AskForAnimations(bus), static (message, _) => message.GetBodyReader().ReadVariantValue().GetBool()));
    }

    private static MessageBuffer AskForAnimations(DBusConnection bus)
    {
        using var writer = bus.GetMessageWriter();
        writer.WriteMethodCallHeader(
            PortalService, "/org/freedesktop/portal/desktop", "org.freedesktop.portal.Settings", "ReadOne", "ss");
        writer.WriteString("org.gnome.desktop.interface");
        writer.WriteString("enable-animations");
        return writer.CreateMessage();
    }

    /// <summary>False when the desktop does not answer.</summary>
    private static async Task<bool> AskAsync(IErrorLog log, string what, Func<DBusConnection, Task<bool>> ask)
    {
        if (DBusAddress.Session is not { } address)
        {
            return false;
        }

        try
        {
            using var bus = new DBusConnection(address);
            await bus.ConnectAsync().AsTask().WaitAsync(AnswerLimit);
            return await ask(bus).WaitAsync(AnswerLimit);
        }
        catch (Exception exception) when (exception is DBusExceptionBase or TimeoutException or IOException or InvalidOperationException)
        {
            log.Write(what, exception);
            return false;
        }
    }

    [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint size, out int value, uint change);
}
