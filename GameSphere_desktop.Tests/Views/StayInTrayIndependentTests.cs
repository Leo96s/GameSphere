using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Tracking;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Updates;
using GameSphere_desktop.Views;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Contract C4: without a tray the app opened with the system can still be reached.</summary>
[Collection(nameof(TestDesk))]
public sealed class StayInTrayIndependentTests
{
    // Private to the app.
    private static T Call<T>(Type type, string method, params object[] arguments) => (T)type
        .GetMethod(method, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, arguments)!;

    [AvaloniaFact]
    public async Task Without_a_tray_it_opens_minimised_after_a_short_wait()
    {
        var log = new MemoryLog();
        var features = typeof(AppPackage).Assembly.GetType("GameSphere_desktop.Views.DesktopFeatures")!;
        Assert.SkipWhen(await Call<Task<bool>>(features, "HasTrayAsync", log), "This PC has a tray.");
        var clock = new ManualClock { SkipsWaits = false };
        using var desk = new TestDesk();
        var windows = new WindowKeeper(() => desk.Main, () => Task.FromResult(false));

        var waiting = Call<Task>(typeof(App), "StayInTrayAsync", windows, log, clock);
        Assert.Null(windows.Window);
        for (var i = 0; i < 4000 && !waiting.IsCompleted; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(2));
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        Assert.True(waiting.IsCompleted);
        var window = windows.Window!;
        Assert.True(window.IsVisible);
        Assert.Equal(WindowState.Minimized, window.WindowState);
        windows.Release();
    }
}
