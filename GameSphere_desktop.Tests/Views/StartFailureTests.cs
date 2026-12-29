using System.Reflection;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Interactivity;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Views;

namespace GameSphere_desktop.Tests.Views;

public sealed class StartFailureTests
{
    [AvaloniaFact]
    public void An_index_of_copies_that_cannot_be_read_shows_the_window_to_try_again()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("The rights of files are of Linux.");
            return;
        }

        using var data = new TemporaryData();
        var index = data.Folder.FilePath("copies.json");
        File.WriteAllText(index, """{"version":1,"copies":[],"waiting":[]}""");
        File.SetUnixFileMode(index, UnixFileMode.None);
        var options = typeof(App).Assembly.GetType("GameSphere_desktop.StartOptions", throwOnError: true)!
            .GetMethod("Read")!.Invoke(null, [new[] { "--data", data.Folder.Path }]);
        var shown = new List<Window>();
        using var opened = Window.WindowOpenedEvent.AddClassHandler<StartFailedWindow>(
            (window, _) => shown.Add(window), RoutingStrategies.Direct);

        try
        {
            typeof(App).GetMethod("Start", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(Avalonia.Application.Current, [null, options]);

            // Only hidden, because closing it quits the app.
            Assert.Single(shown).Hide();
            Assert.Equal(UnixFileMode.None, File.GetUnixFileMode(index));
        }
        finally
        {
            // So that the folder of the test can be deleted.
            File.SetUnixFileMode(index, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }
    }
}
