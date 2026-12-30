using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Tracking;
using GameSphere_desktop.Updates;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Contract C4: without a tray the app opened with the system can still be reached.</summary>
public sealed class StayInTrayIndependentTests
{
    // Internal to the app.
    private static T Call<T>(string method, params object[] arguments) => (T)typeof(AppPackage).Assembly
        .GetType("GameSphere_desktop.Views.DesktopFeatures")!.GetMethod(method)!.Invoke(null, arguments)!;

    [AvaloniaFact]
    public async Task Without_a_tray_it_opens_minimised_after_a_short_wait()
    {
        var log = new MemoryLog();
        Assert.SkipWhen(await Call<Task<bool>>("HasTrayAsync", log), "This PC has a tray.");
        var clock = new ManualClock { SkipsWaits = false };
        var window = new Window();

        var waiting = Call<Task>("StayInTrayAsync", window, log, clock);
        Assert.False(window.IsVisible);
        for (var i = 0; i < 4000 && !waiting.IsCompleted; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(2));
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.True(waiting.IsCompleted);
        Assert.True(window.IsVisible);
        Assert.Equal(WindowState.Minimized, window.WindowState);
        window.Close();
    }
}
