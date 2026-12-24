using System.Net;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Storage;

/// <summary>Risk A6.</summary>
public sealed class CoverCacheTests : IDisposable
{
    private const string Cover = "https://images.igdb.com/igdb/image/upload/t_cover_big_2x/co5.jpg";
    private static readonly byte[] Image = [0xFF, 0xD8, 0xFF, 1, 2, 3];
    private readonly TemporaryData _data = new();
    private readonly MemoryLog _log = new();
    private readonly ManualClock _clock = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _data.Dispose();

    private CoverCache Cache(HttpMessageHandler handler) => new(_data.Folder, handler, _clock, _log);

    private static HttpResponseMessage Picture(byte[] content) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };

    [Fact]
    public async Task A_cover_is_brought_once_and_kept()
    {
        var handler = new FakeHandler(_ => Picture(Image));

        var path = await Cache(handler).GetAsync(Cover, Token);
        // Also after closing the app, and without a connection.
        var again = await Cache(FakeHandler.InOrder(() => throw new HttpRequestException("No route."))).GetAsync(Cover, Token);
        var other = await Cache(handler).GetAsync(Cover.Replace("co5", "co6"), Token);

        Assert.NotNull(path);
        Assert.StartsWith(_data.Folder.Path, path);
        Assert.Equal(Image, await File.ReadAllBytesAsync(path, Token));
        Assert.Equal(path, again);
        Assert.NotEqual(path, other);
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, request => Assert.Null(request.Authorization));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nothing")]
    [InlineData("http://images.igdb.com/a.jpg")]
    [InlineData("https://evil.example.com/a.jpg")]
    [InlineData("https://images.igdb.com.evil.example.com/a.jpg")]
    [InlineData("https://evil.images.igdb.com/a.jpg")]
    [InlineData("https://images.igdb.com@evil.example.com/a.jpg")]
    [InlineData("https://someone@images.igdb.com/a.jpg")]
    [InlineData("https://images.igdb.com:8443/a.jpg")]
    [InlineData("//images.igdb.com/a.jpg")]
    [InlineData("file:///etc/passwd")]
    public async Task Other_places_are_never_asked(string? address)
    {
        var handler = new FakeHandler(_ => Picture(Image));

        Assert.Null(await Cache(handler).GetAsync(address, Token));

        Assert.Empty(handler.Requests);
        Assert.Empty(_data.Files);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task A_cover_has_at_most_2_mb(int more, bool isKept)
    {
        var path = await Cache(new FakeHandler(_ => Picture(new byte[(2 * 1024 * 1024) + more]))).GetAsync(Cover, Token);

        Assert.Equal(isKept, path is not null);
        Assert.Equal(isKept ? 1 : 0, _data.Files.Length);
    }

    [Theory]
    [InlineData(404)]
    [InlineData(500)]
    [InlineData(302)]
    [InlineData(0)]
    public async Task A_cover_that_fails_is_only_missing_and_can_be_asked_again(int status)
    {
        var works = false;
        var handler = new FakeHandler(_ =>
        {
            if (works)
            {
                return Picture(Image);
            }

            if (status == 0)
            {
                throw new HttpRequestException("No route.");
            }

            var response = FakeHandler.Error(status);
            response.Headers.Location = new Uri("https://evil.example.com/a.jpg");
            return response;
        });
        var cache = Cache(handler);

        Assert.Null(await cache.GetAsync(Cover, Token));
        Assert.Empty(_data.Files);
        Assert.Single(handler.Requests);
        works = true;
        Assert.NotNull(await cache.GetAsync(Cover, Token));
    }

    [Fact]
    public async Task A_cover_that_never_arrives_is_given_up()
    {
        var handler = new FakeHandler(async request =>
        {
            _clock.Advance(TimeSpan.FromMinutes(1));
            Assert.True(request.Token.IsCancellationRequested);
            return await Task.FromCanceled<HttpResponseMessage>(request.Token);
        });

        Assert.Null(await Cache(handler).GetAsync(Cover, Token));
    }

    [Fact]
    public async Task Many_requests_for_the_same_cover_leave_one_file()
    {
        var downloads = 0;
        var cache = Cache(new FakeHandler(async _ =>
        {
            Interlocked.Increment(ref downloads);
            await Task.Yield();
            return Picture(Image);
        }));

        var paths = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => cache.GetAsync(Cover, Token)));

        Assert.NotNull(Assert.Single(paths.Distinct()));
        Assert.Equal(1, downloads);
        Assert.Equal(Image, await File.ReadAllBytesAsync(Assert.Single(_data.Files), Token));
    }

    [Fact]
    public async Task Icons_only_come_from_the_host_of_steam_and_go_with_the_covers()
    {
        const string icon = "https://shared.akamai.steamstatic.com/community_assets/images/apps/1/a.jpg";
        var handler = new FakeHandler(_ => Picture(Image));
        var icons = new CoverCache(_data.Folder, handler, _clock, _log, "icons", "shared.akamai.steamstatic.com");

        Assert.Null(await icons.GetAsync(Cover, Token));
        Assert.Null(await icons.GetAsync(icon.Replace("https", "http"), Token));
        var path = await icons.GetAsync(icon, Token);

        Assert.Single(handler.Requests);
        Assert.True(File.Exists(path));
        Assert.True(icons.Clear());
        Assert.False(File.Exists(path));
        Assert.True(icons.Clear());
    }

    [Fact]
    public async Task A_download_that_ends_after_clearing_keeps_nothing()
    {
        var gate = new TaskCompletionSource();
        var cache = Cache(new FakeHandler(async _ =>
        {
            await gate.Task;
            return Picture(Image);
        }));
        var bringing = cache.GetAsync(Cover, Token);

        cache.Clear();
        gate.SetResult();

        Assert.Null(await bringing);
        Assert.Empty(_data.Files);
    }
}
