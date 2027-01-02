using System.Reflection;

namespace GameSphere_desktop.Tests.Views;

/// <summary>
/// Compiled to native code, each process on Linux has named mutexes of its own, so what stops a second app there has to be
/// something that the system holds. The package proof opens the app twice to check it for real.
/// </summary>
public sealed class SingleInstanceLockTests
{
    [Fact]
    public void On_Linux_the_open_app_holds_a_lock_that_another_process_would_see()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows has the mutex.");
        var name = "GameSphere-test-" + Guid.NewGuid().ToString("N");
        var type = typeof(App).Assembly.GetType("GameSphere_desktop.SingleInstance", throwOnError: true)!;
        var runtime = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        var folder = Directory.Exists(runtime)
            ? runtime
            : Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        var path = Path.Combine(folder, name + ".lock");
        var instance = (IDisposable)type.GetMethod("TryTake", BindingFlags.Public | BindingFlags.Static)!.Invoke(null, [name])!;
        try
        {
            Assert.Throws<IOException>(() => new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None).Dispose());
        }
        finally
        {
            instance.Dispose();
        }

        new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None).Dispose();
        File.Delete(path);
    }
}
