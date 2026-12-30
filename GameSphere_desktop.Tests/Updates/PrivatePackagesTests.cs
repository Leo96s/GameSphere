using System.Security.Cryptography;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Updates;
using Velopack.Locators;

namespace GameSphere_desktop.Tests.Updates;

/// <summary>Contract B5: what is installed comes from a folder of the person, and is what was published.</summary>
public sealed class PrivatePackagesTests : IDisposable
{
    private const UnixFileMode OnlyOwner = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private readonly TemporaryData _data = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _data.Dispose();

    private string At(string name) => _data.Folder.FilePath(name);

    [Fact]
    public void The_folder_is_in_the_cache_of_the_person_and_never_in_the_data()
    {
        var home = At("home");
        var data = Path.Combine(home, ".local", "share", "GameSphere");
        var usual = Path.Combine(home, ".cache", "GameSphereApp", "packages");

        Assert.Equal(Path.Combine(At("cache"), "GameSphereApp", "packages"), PrivatePackages.Folder(At("cache"), home, data));
        Assert.Equal(usual, PrivatePackages.Folder(null, home, data));
        Assert.Equal(usual, PrivatePackages.Folder("", home, data));
        Assert.Equal(usual, PrivatePackages.Folder("relative/cache", home, data));
        Assert.Equal(usual, PrivatePackages.Folder(data, home, data));
        Assert.Equal(usual, PrivatePackages.Folder(Path.Combine(data, "cache"), home, data));
    }

    [Fact]
    public void Only_a_folder_that_is_of_the_person_alone_is_used()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Modes and links of Linux.");
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        var made = At(Path.Combine("new", "GameSphereApp", "packages"));
        Assert.Equal(made, PrivatePackages.Open(made, new MemoryLog()));
        Assert.Equal(OnlyOwner, File.GetUnixFileMode(made));
        Assert.Equal(OnlyOwner, File.GetUnixFileMode(Path.GetDirectoryName(made)!));
        Assert.Equal(made, PrivatePackages.Open(made, new MemoryLog()));

        var open = At(Path.Combine("open", "GameSphereApp", "packages"));
        Directory.CreateDirectory(open);
        File.SetUnixFileMode(open, OnlyOwner | UnixFileMode.OtherWrite);
        Assert.Null(PrivatePackages.Open(open, new MemoryLog()));

        var target = Directory.CreateDirectory(At("target"), OnlyOwner).FullName;
        Directory.CreateDirectory(At("linked"), OnlyOwner);
        Directory.CreateSymbolicLink(At(Path.Combine("linked", "GameSphereApp")), target);
        Assert.Null(PrivatePackages.Open(At(Path.Combine("linked", "GameSphereApp", "packages")), new MemoryLog()));
        Assert.Empty(Directory.GetFileSystemEntries(target));
    }

    [Fact]
    public void Velopack_is_given_that_folder()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "The locator of Linux.");
        if (!OperatingSystem.IsLinux())
        {
            return;
        }

        IVelopackLocator locator = new PrivateLinuxLocator(At("packages"));

        Assert.Equal(At("packages"), locator.PackagesDir);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_package_changed_after_it_was_downloaded_is_never_installed(bool isChanged)
    {
        var (feed, packages, root) = (Make("feed"), Make("packages"), Make("root"));
        const string file = "GameSphereApp-0.2.0-full.nupkg";
        File.WriteAllText(Path.Combine(feed, file), "the published package");
        // The installer that Velopack starts: a script that does nothing.
        Assert.SkipUnless(isChanged || OperatingSystem.IsLinux(), "A script stands for the installer.");
        File.WriteAllText(Path.Combine(root, "Update"), "#!/bin/sh\nexit 0\n");
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(Path.Combine(root, "Update"), OnlyOwner);
        }
        var bytes = File.ReadAllBytes(Path.Combine(feed, file));
        File.WriteAllText(Path.Combine(feed, "releases.linux.json"),
            $$"""
            {"Assets":[{"PackageId":"GameSphereApp","Version":"0.2.0","Type":"Full","FileName":"{{file}}",
              "SHA256":"{{Convert.ToHexString(SHA256.HashData(bytes))}}","Size":{{bytes.Length}}}]}
            """);
        var locator = new TestVelopackLocator("GameSphereApp", "0.1.0", packages, root, root, Path.Combine(root, "Update"), "linux");
        var updater = new VelopackUpdater(VelopackUpdater.SourceFor(feed), locator, new MemoryLog());
        var found = await updater.CheckAsync(Token);
        await updater.DownloadAsync(found!, _ => { }, Token);
        if (isChanged)
        {
            // Same size.
            File.WriteAllText(Path.Combine(packages, file), "the replaced! package");
        }

        var failed = Record.Exception(() => updater.ApplyOnExit(found!, []));

        Assert.Equal(isChanged ? UpdateFailure.Match : null, (failed as UpdateException)?.Failure);
        Assert.Equal(!isChanged, File.Exists(Path.Combine(packages, file)));
    }

    private string Make(string name) => Directory.CreateDirectory(At(name)).FullName;
}
