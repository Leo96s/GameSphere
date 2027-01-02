using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Views;

namespace GameSphere_desktop.Tests.Views;

[Collection(nameof(TestDesk))]
public sealed class WindowCorrectionTests
{
    private static async Task SettleAsync()
    {
        for (var pass = 0; pass < 10; pass++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
    }

    private static ScrollViewer Scroll(WindowKeeper keeper) => keeper.Window!.GetVisualDescendants().OfType<ScrollViewer>()
        .First(viewer => viewer.IsEffectivelyVisible && viewer.Extent.Height > viewer.Viewport.Height);

    [AvaloniaTheory]
    [InlineData(WindowState.Normal)]
    [InlineData(WindowState.Maximized)]
    public async Task Opened_again_the_window_is_as_it_was(WindowState state)
    {
        using var desk = new TestDesk();
        await desk.Main.StartAsync();
        var keeper = new WindowKeeper(() => desk.Main, () => Task.FromResult(true));
        keeper.Show();
        (keeper.Window!.Width, keeper.Window.Height) = (640, 600);
        keeper.Window.Position = new PixelPoint(120, 80);
        desk.Main.IsPreferences = true;
        await SettleAsync();
        keeper.Window.WindowState = state;
        await SettleAsync();
        Scroll(keeper).Offset = new Vector(0, 150);
        await SettleAsync();
        var offset = Scroll(keeper).Offset;
        Assert.True(offset.Y > 0);

        keeper.Release();
        keeper.Show();
        await SettleAsync();

        Assert.Equal(state, keeper.Window!.WindowState);
        Assert.Equal(offset, Scroll(keeper).Offset);
        keeper.Window.WindowState = WindowState.Normal;
        Assert.Equal((640, 600), (keeper.Window.Width, keeper.Window.Height));
        Assert.Equal(new PixelPoint(120, 80), keeper.Window.Position);
        keeper.Release();
    }

    [AvaloniaFact]
    public async Task A_page_asked_for_outside_the_thread_of_the_window_opens_in_it()
    {
        var keeper = new WindowKeeper(() => throw new InvalidOperationException("No window is needed."), () => Task.FromResult(true));
        var wasInThread = false;
        var system = new WindowDesktop(keeper, () => { }, (_, _) =>
        {
            wasInThread = Dispatcher.UIThread.CheckAccess();
            return Task.FromResult(true);
        });

        await Task.Run(() => system.OpenAsync(new Uri("https://example.org/")), TestContext.Current.CancellationToken);

        Assert.True(wasInThread);
    }

    [AvaloniaFact]
    public async Task A_launcher_that_fails_is_the_failure_that_is_expected()
    {
        var keeper = new WindowKeeper(() => throw new InvalidOperationException("No window is needed."), () => Task.FromResult(true));
        var system = new WindowDesktop(keeper, () => { }, (_, _) => throw new InvalidOperationException("No launcher."));

        await Assert.ThrowsAsync<IOException>(() => system.OpenAsync(new Uri("https://example.org/")));
    }
}
