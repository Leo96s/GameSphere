using System.Security.Cryptography;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Updates;
using Velopack.Locators;

namespace GameSphere_desktop.Tests.Updates;

/// <summary>Contract B5, B10 and F4, with the real Velopack over a folder: no network and no installation.</summary>
public sealed class VelopackUpdaterTests : IDisposable
{
    private readonly TemporaryData _data = new();
    private readonly string _feed;
    private readonly string _packages;
    private readonly string _root;

    public VelopackUpdaterTests()
    {
        (_feed, _packages, _root) = (Folder("feed"), Folder("packages"), Folder("root"));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _data.Dispose();

    [Fact]
    public async Task A_newer_package_is_found_and_downloaded()
    {
        Publish("0.1.1", "the new package");
        var updater = Updater("0.1.0");

        var found = await updater.CheckAsync(Token);
        Assert.NotNull(found);
        await updater.DownloadAsync(found, _ => { }, Token);

        Assert.Equal("0.1.1", found.Version);
        Assert.Equal("some notes", found.Notes);
        Assert.Equal("the new package", File.ReadAllText(Path.Combine(_packages, "GameSphereApp-0.1.1-full.nupkg")));
    }

    [Theory]
    [InlineData("0.1.1")]
    [InlineData("0.2.0")]
    public async Task The_same_or_an_older_one_is_never_installed(string current)
    {
        Publish("0.1.1", "the package");

        Assert.Null(await Updater(current).CheckAsync(Token));
    }

    [Fact]
    public async Task A_package_that_is_not_what_was_published_is_not_used()
    {
        Publish("0.1.1", "the new package");
        File.WriteAllText(Path.Combine(_feed, "GameSphereApp-0.1.1-full.nupkg"), "another package");
        var updater = Updater("0.1.0");
        var found = await updater.CheckAsync(Token);

        var failed = await Assert.ThrowsAsync<UpdateException>(() => updater.DownloadAsync(found!, _ => { }, Token));

        Assert.Equal(UpdateFailure.Match, failed.Failure);
        Assert.False(File.Exists(Path.Combine(_packages, "GameSphereApp-0.1.1-full.nupkg")));
    }

    [Fact]
    public async Task Without_space_nothing_is_downloaded()
    {
        Publish("0.1.1", "the new package");
        var updater = Updater("0.1.0", free: 3);
        var found = await updater.CheckAsync(Token);

        var failed = await Assert.ThrowsAsync<UpdateException>(() => updater.DownloadAsync(found!, _ => { }, Token));

        Assert.Equal(UpdateFailure.Space, failed.Failure);
        Assert.Empty(Directory.GetFiles(_packages, "*.nupkg"));
    }

    [Fact]
    public void Only_a_folder_that_takes_files_can_be_replaced()
    {
        Assert.True(Updater("0.1.0").CanReplace());
        Assert.Empty(Directory.GetFiles(_root));

        Directory.Delete(_root);
        _ = File.Create(_root + ".gone");

        // The AppImage is a file, and its folder is what is written in.
        Assert.True(Updater("0.1.0", _root + ".gone").CanReplace());
        Assert.False(Updater("0.1.0", Path.Combine(_root, "missing", "app")).CanReplace());
    }

    private string Folder(string name) => Directory.CreateDirectory(_data.Folder.FilePath(name)).FullName;

    private VelopackUpdater Updater(string current, string? root = null, long free = long.MaxValue)
    {
        var locator = new TestVelopackLocator(
            "GameSphereApp", current, _packages, _root, root ?? _root, Path.Combine(_root, "Update"), "linux");
        return new VelopackUpdater(VelopackUpdater.SourceFor(_feed), locator, new MemoryLog(), _ => free);
    }

    private void Publish(string version, string content)
    {
        var file = $"GameSphereApp-{version}-full.nupkg";
        File.WriteAllText(Path.Combine(_feed, file), content);
        var bytes = File.ReadAllBytes(Path.Combine(_feed, file));
        File.WriteAllText(Path.Combine(_feed, "releases.linux.json"),
            $$"""
            {"Assets":[{"PackageId":"GameSphereApp","Version":"{{version}}","Type":"Full","FileName":"{{file}}",
              "SHA1":"{{Convert.ToHexString(SHA1.HashData(bytes))}}","SHA256":"{{Convert.ToHexString(SHA256.HashData(bytes))}}",
              "Size":{{bytes.Length}},"NotesMarkdown":"some notes"}]}
            """);
    }
}
