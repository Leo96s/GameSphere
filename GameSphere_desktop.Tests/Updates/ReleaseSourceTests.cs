using GameSphere_desktop.Updates;
using Velopack.Logging;
using Velopack.Sources;

namespace GameSphere_desktop.Tests.Updates;

/// <summary>Contract B1 and B2: only the releases of the app, over https, from the address set when building.</summary>
public sealed class ReleaseSourceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Only_published_releases_of_the_app_are_read_newest_first()
    {
        var files = new FakeDownloader(
            Release("v9.0.0"), Release("desktop-v0.1.0"), Release("desktop-v0.3.0", draft: true), Release("desktop-v0.2.0"),
            Release("desktop-vnext"), Release("desktop-v0.10.0"), Release("desktop-v0.0.1"));

        var feed = await new ReleaseSource("https://github.com/owner/repo", files)
            .GetReleaseFeed(new NullVelopackLogger(), "GameSphereApp", "linux");

        Assert.Equal("https://api.github.com/repos/owner/repo/releases?per_page=100&page=1", files.Listed);
        // Ten newest of everything would miss them; and only the newest ones have their index read.
        Assert.Equal(["desktop-v0.10.0", "desktop-v0.2.0", "desktop-v0.1.0"], files.Read);
        Assert.Equal(3, feed.Assets.Length);
    }

    [Theory]
    [InlineData("desktop-v1.0.0-.")]
    [InlineData("desktop-v1.0.0-a..b")]
    [InlineData("desktop-v1.0.0--")]
    public async Task A_badly_made_tag_is_left_out_and_never_the_whole_list(string tag)
    {
        var files = new FakeDownloader(Release(tag), Release("desktop-v0.2.0"));

        await new ReleaseSource("https://github.com/owner/repo", files)
            .GetReleaseFeed(new NullVelopackLogger(), "GameSphereApp", "linux");

        Assert.Contains("desktop-v0.2.0", files.Read);
    }

    [Fact]
    public async Task An_index_that_is_not_over_https_is_not_read()
    {
        var files = new FakeDownloader(Release("desktop-v0.2.0", scheme: "http"));

        var feed = await new ReleaseSource("https://github.com/owner/repo", files)
            .GetReleaseFeed(new NullVelopackLogger(), "GameSphereApp", "linux");

        Assert.Empty(files.Read);
        Assert.Empty(feed.Assets);
    }

    [Fact]
    public void The_source_of_the_build_is_the_public_repository() =>
        Assert.Equal("https://github.com/Leo96s/GameSphere", VelopackUpdater.BuiltSource);

    [Fact]
    public void Only_https_and_a_folder_are_sources()
    {
        Assert.IsType<ReleaseSource>(VelopackUpdater.SourceFor("https://github.com/owner/repo"));
        Assert.IsType<SimpleFileSource>(VelopackUpdater.SourceFor(Path.GetTempPath()));
        Assert.Throws<InvalidOperationException>(() => VelopackUpdater.SourceFor("http://github.com/owner/repo"));
    }

    private static string Release(string tag, bool draft = false, string scheme = "https") => $$"""
        {"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":true,"published_at":"2026-12-30T10:00:00Z",
         "assets":[{"name":"releases.linux.json","browser_download_url":"{{scheme}}://example.test/{{tag}}/releases.linux.json"}]}
        """;

    private sealed class FakeDownloader(params string[] releases) : IFileDownloader
    {
        public string? Listed { get; private set; }

        public List<string> Read { get; } = [];

        public Task<string> DownloadString(string url, IDictionary<string, string>? headers = null, double timeout = 30)
        {
            Token.ThrowIfCancellationRequested();
            Listed = url;
            return Task.FromResult($"[{string.Join(',', releases)}]");
        }

        public Task<byte[]> DownloadBytes(string url, IDictionary<string, string>? headers = null, double timeout = 30)
        {
            var tag = url.Split('/')[^2];
            Read.Add(tag);
            if (tag.Contains("-v1.", StringComparison.Ordinal))
            {
                return Task.FromResult(System.Text.Encoding.UTF8.GetBytes("""{"Assets":[]}"""));
            }

            return Task.FromResult(System.Text.Encoding.UTF8.GetBytes(
                $$"""{"Assets":[{"PackageId":"GameSphereApp","Version":"{{tag[9..]}}","Type":"Full","FileName":"a.nupkg","Size":1}]}"""));
        }

        public Task DownloadFile(
            string url, string targetFile, Action<int> progress, IDictionary<string, string>? headers = null, double timeout = 30,
            CancellationToken cancelToken = default) => throw new NotSupportedException();
    }
}
