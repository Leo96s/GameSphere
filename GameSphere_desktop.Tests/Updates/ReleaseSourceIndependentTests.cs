using System.Security.Cryptography;
using System.Text;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Updates;
using Velopack.Locators;
using Velopack.Logging;
using Velopack.Sources;

namespace GameSphere_desktop.Tests.Updates;

/// <summary>Contract A3, B1, B5, B10 and F3, over the real source and the real Velopack, with no network.</summary>
public sealed class ReleaseSourceIndependentTests : IDisposable
{
    private readonly TemporaryData _data = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _data.Dispose();

    [Theory]
    [InlineData("desktop-v1.2")]
    [InlineData("desktop-vX")]
    [InlineData("desktop-v1.0.0.0")]
    [InlineData("v9.9.9")]
    [InlineData("Desktop-v9.9.9")]
    [InlineData("xdesktop-v9.9.9")]
    [InlineData("desktop-v1.0.0-beta..1")]
    [InlineData("desktop-v1.0.0-01")]
    [InlineData("desktop-v01.0.0")]
    [InlineData("desktop-v1.0.0+build")]
    public async Task A_strange_tag_never_hides_the_good_version(string tag)
    {
        var files = new Files(Release(tag, assets: false), Release("desktop-v0.2.0"));

        var found = await Updater(files).CheckAsync(Token);

        Assert.Equal("0.2.0", found?.Version);
    }

    [Fact]
    public async Task A_newest_release_without_files_does_not_hide_the_one_before()
    {
        var files = new Files(Release("desktop-v0.3.0", assets: false), Release("desktop-v0.2.0"),
            """{"tag_name":"desktop-v0.4.0","draft":false,"published_at":"2026-12-30T10:00:00Z","assets":null}""", "null");

        Assert.Equal("0.2.0", (await Updater(files).CheckAsync(Token))?.Version);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html>")]
    [InlineData("""{"message":"API rate limit exceeded"}""")]
    [InlineData("[{\"tag_name\":")]
    public async Task A_broken_list_is_an_error_and_never_that_this_is_the_newest(string answer)
    {
        var files = new Files { Answer = answer };

        await Assert.ThrowsAnyAsync<Exception>(() => Updater(files).CheckAsync(Token));
    }

    [Theory]
    [InlineData("0.2.0")]
    [InlineData("0.3.0")]
    public async Task It_never_goes_down_or_back(string current)
    {
        var files = new Files(Release("desktop-v0.1.9"), Release("desktop-v0.2.0"));

        Assert.Null(await Updater(files, current).CheckAsync(Token));
    }

    [Fact]
    public async Task A_wrong_hash_and_a_cut_connection_are_told_apart_and_leave_nothing()
    {
        var files = new Files(Release("desktop-v0.2.0")) { Content = "something else" };
        var updater = Updater(files);
        var found = await updater.CheckAsync(Token);

        var wrong = await Assert.ThrowsAsync<UpdateException>(() => updater.DownloadAsync(found!, _ => { }, Token));
        files.OnDownload = new HttpRequestException("cut");
        var cut = await Assert.ThrowsAsync<UpdateException>(() => updater.DownloadAsync(found!, _ => { }, Token));

        Assert.Equal((UpdateFailure.Match, UpdateFailure.Network), (wrong.Failure, cut.Failure));
        Assert.Empty(Directory.GetFiles(_data.Folder.FilePath("packages"), "*.nupkg"));
    }

    [Theory]
    [InlineData("../escaped.nupkg")]
    [InlineData("../../escaped.nupkg")]
    public async Task A_file_name_with_a_path_never_writes_outside_the_packages(string name)
    {
        var files = new Files(Release("desktop-v0.2.0", package: name)) { FileName = name };
        var updater = Updater(files);

        try
        {
            if (await updater.CheckAsync(Token) is { } found)
            {
                await updater.DownloadAsync(found, _ => { }, Token);
            }
        }
        catch (Exception)
        {
            // Refusing it is also right.
        }

        Assert.DoesNotContain(
            Directory.GetFiles(_data.Folder.Path, "escaped*", SearchOption.AllDirectories),
            file => Path.GetDirectoryName(file) != _data.Folder.FilePath("packages"));
    }

    [Theory]
    [InlineData("[pt]\nVê https://example.test\n[en]\nx")]
    [InlineData("[pt]\n**forte**\n[en]\nx")]
    [InlineData("[pt]\n<b>forte</b>\n[en]\nx")]
    [InlineData("[pt]\n[aqui](x)\n[en]\nx")]
    [InlineData("[pt]\nsino \u0007\n[en]\nx")]
    [InlineData("[pt]\nescape \u001b[31m\n[en]\nx")]
    [InlineData("[pt]\n1\n2\n3\n4\n[en]\nx")]
    [InlineData("## Novidades\n- uma")]
    [InlineData("[en]\nOnly English")]
    public void Notes_that_are_not_plain_or_not_in_the_language_show_nothing(string text) =>
        Assert.Empty(ReleaseNotes.Read(text, Language.Portuguese));

    [Fact]
    public void Notes_have_a_longest_line_and_take_windows_line_ends()
    {
        Assert.Empty(ReleaseNotes.Read($"[pt]\n{new string('a', 201)}\n[en]\nx", Language.Portuguese));
        Assert.Equal(["um", "dois"], ReleaseNotes.Read("\uFEFF[pt]\r\num\r\ndois\r\n[en]\r\none\r\n", Language.Portuguese));
    }

    [Fact]
    public void The_data_folder_and_the_package_folder_never_contain_each_other()
    {
        var local = Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify);
        var data = DataFolder.Default.Path + Path.DirectorySeparatorChar;
        // Where Velopack installs on Windows, and where it keeps the packages on Linux.
        string[] packages = [Path.Combine(local, AppPackage.Id), Path.Combine("/var/tmp/velopack", AppPackage.Id)];

        Assert.All(packages.Select(folder => folder + Path.DirectorySeparatorChar), folder =>
        {
            Assert.False(folder.StartsWith(data, StringComparison.OrdinalIgnoreCase));
            Assert.False(data.StartsWith(folder, StringComparison.OrdinalIgnoreCase));
        });
    }

    private VelopackUpdater Updater(Files files, string current = "0.1.0")
    {
        var packages = Directory.CreateDirectory(_data.Folder.FilePath("packages")).FullName;
        var root = Directory.CreateDirectory(_data.Folder.FilePath("root")).FullName;
        var locator = new TestVelopackLocator(
            "GameSphereApp", current, packages, root, root, Path.Combine(root, "Update"), "linux");
        return new VelopackUpdater(
            new ReleaseSource("https://github.com/owner/repo", files), locator, new MemoryLog(), _ => long.MaxValue);
    }

    private static string Release(string tag, bool assets = true, string package = "a.nupkg")
    {
        var files = assets
            ? $$"""
              {"name":"releases.linux.json","browser_download_url":"https://example.test/{{tag}}/releases.linux.json"},
              {"name":"{{package}}","browser_download_url":"https://example.test/{{tag}}/package"}
              """
            : string.Empty;
        return $$"""{"tag_name":"{{tag}}","draft":false,"prerelease":true,"published_at":"2026-12-30T10:00:00Z","assets":[{{files}}]}""";
    }

    private sealed class Files(params string[] releases) : IFileDownloader
    {
        public string? Answer { get; init; }

        public string Content { get; init; } = "the package";

        public string FileName { get; init; } = "a.nupkg";

        public Exception? OnDownload { get; set; }

        public Task<string> DownloadString(string url, IDictionary<string, string>? headers = null, double timeout = 30) =>
            Task.FromResult(Answer ?? $"[{string.Join(',', releases)}]");

        public Task<byte[]> DownloadBytes(string url, IDictionary<string, string>? headers = null, double timeout = 30)
        {
            var version = url.Split('/')[^2]["desktop-v".Length..];
            var bytes = Encoding.UTF8.GetBytes("the package");
            return Task.FromResult(Encoding.UTF8.GetBytes($$"""
                {"Assets":[{"PackageId":"GameSphereApp","Version":"{{version}}","Type":"Full","FileName":"{{FileName}}",
                  "SHA1":"{{Convert.ToHexString(SHA1.HashData(bytes))}}","SHA256":"{{Convert.ToHexString(SHA256.HashData(bytes))}}",
                  "Size":{{bytes.Length}}}]}
                """));
        }

        public Task DownloadFile(
            string url, string targetFile, Action<int> progress, IDictionary<string, string>? headers = null, double timeout = 30,
            CancellationToken cancelToken = default)
        {
            if (OnDownload is not null)
            {
                return Task.FromException(OnDownload);
            }

            File.WriteAllText(targetFile, Content);
            return Task.CompletedTask;
        }
    }
}
