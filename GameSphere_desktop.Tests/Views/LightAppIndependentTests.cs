using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;
using GameSphere_desktop.Views;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Contract A3 on every screen that the tests know: closed, nothing of the window is kept, and it comes back the same.</summary>
[Collection(nameof(TestDesk))]
public sealed class LightAppWindowIndependentTests
{
    public static TheoryData<string> Names() => new(Screens.Names);

    [AvaloniaTheory]
    [MemberData(nameof(Names), DisableDiscoveryEnumeration = false)]
    public async Task Closed_nothing_is_kept_and_opened_again_it_shows_the_same(string screen)
    {
        var desk = await Screens.OpenAsync(screen);
        try
        {
            var keeper = new WindowKeeper(() => desk.Main, () => Task.FromResult(true));
            keeper.Show();
            var shown = desk.Main.Screen;
            // Until what was being read has ended.
            var texts = "";
            for (var same = 0; same < 25; same++)
            {
                Settle();
                await Task.Delay(20, TestContext.Current.CancellationToken);
                if (Shown(keeper) is var now && now != texts)
                {
                    (texts, same) = (now, 0);
                }
            }

            var alive = Close(keeper);
            for (var i = 0; i < 100 && alive.Any(found => found.Reference.IsAlive); i++)
            {
                Settle();
                GC.Collect();
                GC.WaitForPendingFinalizers();
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            Assert.Empty(alive.Where(found => found.Reference.IsAlive).Select(found => found.Name).Distinct());
            keeper.Show();
            Settle();
            Assert.Same(shown, desk.Main.Screen);
            Assert.Equal(texts, Shown(keeper));
            keeper.Release();
        }
        finally
        {
            desk.Dispose();
            Texts.Shared.Language = Language.Portuguese;
        }
    }

    private static void Settle()
    {
        for (var i = 0; i < 3; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        }

        Dispatcher.UIThread.RunJobs();
    }

    // What the person reads and typed.
    private static string Shown(WindowKeeper keeper) => string.Join('\n', keeper.Window!.GetVisualDescendants()
        .OfType<Control>().Where(control => control.IsEffectivelyVisible)
        .Select(control => control switch { TextBox box => "box " + box.Text, TextBlock block => block.Text, _ => null })
        .Where(text => text is not null));

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<(string Name, WeakReference Reference)> Close(WindowKeeper keeper)
    {
        var window = keeper.Window!;
        var alive = new List<(string, WeakReference)> { ("window", new WeakReference(window)) };
        alive.AddRange(window.GetVisualDescendants().OfType<UserControl>()
            .Select(found => (found.GetType().Name, new WeakReference(found))));
        keeper.Release();
        return alive;
    }
}

/// <summary>Changes the environment of the process, so it runs alone.</summary>
[CollectionDefinition(nameof(LightAppInstanceIndependentTests), DisableParallelization = true)]
[Collection(nameof(LightAppInstanceIndependentTests))]
public sealed class LightAppInstanceIndependentTests : IDisposable
{
    private readonly TemporaryData _data = new();
    private readonly string? _runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
    private readonly string? _home = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
    private readonly string _name = "GameSphere-test-" + Guid.NewGuid().ToString("N");

    public LightAppInstanceIndependentTests() =>
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", Path.Combine(_data.Folder.Path, "data", "share"));

    public void Dispose()
    {
        Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", _runtime);
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", _home);
        _data.Dispose();
    }

    private IDisposable? Take()
    {
        var method = typeof(App).Assembly.GetType("GameSphere_desktop.SingleInstance")!
            .GetMethod("TryTake", BindingFlags.Public | BindingFlags.Static)!;
        return (IDisposable?)method.Invoke(null, BindingFlags.DoNotWrapExceptions, null, [_name], null);
    }

    [Fact]
    public void A_lock_file_left_behind_does_not_stop_the_app_and_only_one_is_open()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the mutex.");
        Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", _data.Folder.Path);
        File.WriteAllText(_data.Folder.FilePath(_name + ".lock"), "left by a process that was killed");

        using (var first = Take())
        {
            Assert.NotNull(first);
            Assert.Null(Take());
        }

        using var again = Take();
        Assert.NotNull(again);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void With_no_runtime_folder_the_app_still_opens(bool isUnset)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the mutex.");
        Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", isUnset ? null : Path.Combine(_data.Folder.Path, "gone"));

        using var first = Take();

        Assert.NotNull(first);
        Assert.Null(Take());
    }

    [Fact]
    public void A_runtime_folder_without_permission_does_not_stop_the_app()
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess)
        {
            Assert.Skip("Needs a folder that refuses.");
            return;
        }

        var folder = Directory.CreateDirectory(Path.Combine(_data.Folder.Path, "closed")).FullName;
        Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            using var first = Take();
            Assert.NotNull(first);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void With_no_folder_that_can_be_used_the_app_starts_without_the_lock()
    {
        if (OperatingSystem.IsWindows() || Environment.IsPrivilegedProcess)
        {
            Assert.Skip("Needs a folder that refuses.");
            return;
        }

        var folder = Directory.CreateDirectory(Path.Combine(_data.Folder.Path, "shut")).FullName;
        Environment.SetEnvironmentVariable("XDG_RUNTIME_DIR", folder);
        Environment.SetEnvironmentVariable("XDG_DATA_HOME", folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            using var first = Take();
            Assert.NotNull(first);
        }
        finally
        {
            File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }
}
