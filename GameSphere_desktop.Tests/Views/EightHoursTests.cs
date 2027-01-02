using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Alone, so that the memory of other tests is not counted.</summary>
[CollectionDefinition(nameof(EightHoursTests), DisableParallelization = true)]
public sealed class EightHoursCollection;

/// <summary>Contract A4: in eight simulated hours the memory does not keep growing.</summary>
[Collection(nameof(EightHoursTests))]
public sealed class EightHoursTests
{
    private static readonly TimeSpan Step = TimeSpan.FromSeconds(10);
    private const int StepsInAnHour = 360;

    [AvaloniaFact]
    public async Task Eight_hours_of_games_and_windows_do_not_grow_the_memory()
    {
        using var desk = new TestDesk().With(TestDesk.Game("Hades"));
        await desk.ImportAsync();
        var (keeper, main, _) = MemoryAfterCloseTests.Wire(desk);
        await main.StartAsync(inBackground: true);
        var windows = new List<WeakReference>();
        var after = new List<long>();

        for (var hour = 1; hour <= 8; hour++)
        {
            for (var step = 0; step < StepsInAnHour; step++)
            {
                // Open for half of each half hour.
                desk.Programs.Running = step % 180 < 90
                    ? [new RunningProgram(1, "/pc/home/games/Hades/hades", [])]
                    : [];
                await NextLookAsync(desk);
            }

            windows.Add(OpenAndClose(keeper));
            for (var i = 0; i < 5; i++)
            {
                Dispatcher.UIThread.RunJobs();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Task.Delay(20, TestContext.Current.CancellationToken);
            }

            after.Add(GC.GetTotalMemory(forceFullCollection: true));
        }

        // The sessions were really counted and sent.
        Assert.NotNull(desk.Kept("Hades").LastSession);
        Assert.Empty(desk.Log.Entries);
        Assert.All(windows.SkipLast(1), window => Assert.False(window.IsAlive));
        Assert.True(after[7] - after[1] < 4 * 1024 * 1024, $"From {after[1] / 1024} KB to {after[7] / 1024} KB.");
    }

    private static async Task NextLookAsync(TestDesk desk)
    {
        var looks = desk.Programs.Looks;
        desk.Clock.Advance(Step);
        for (var tries = 1; desk.Programs.Looks == looks; tries++)
        {
            Assert.True(tries < 5000, "The programs are no longer looked at.");
            await Task.Delay(1, TestContext.Current.CancellationToken);
            // The loop may not have been waiting yet when the clock moved.
            if (tries % 50 == 0)
            {
                desk.Clock.Advance(Step);
            }
        }
    }

    private static WeakReference OpenAndClose(GameSphere_desktop.Views.WindowKeeper keeper)
    {
        keeper.Show();
        Dispatcher.UIThread.RunJobs();
        var window = new WeakReference(keeper.Window);
        keeper.Release();
        Dispatcher.UIThread.RunJobs();
        return window;
    }
}
