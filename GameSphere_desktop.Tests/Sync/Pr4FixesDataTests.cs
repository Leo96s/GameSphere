using System.Collections;
using System.Net;
using System.Text.Json;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>What the review of the library found in the answers and in what is kept of them.</summary>
public sealed class Pr4FixesDataTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static GameSphereApi Answering(object answer) =>
        new(new FakeHandler(_ => FakeHandler.Json(JsonSerializer.Serialize(answer, TestJson.Plain))), ServerAddress.Default, () => "gsd_a", new ManualClock());

    [Theory]
    [InlineData("new-one_2.0", "new-one_2.0")]
    [InlineData("new\u202e\n <medal>!", "newmedal")]
    [InlineData("!!!", null)]
    public async Task Ids_the_app_does_not_know_keep_only_plain_characters(string id, string? kept)
    {
        var medals = await Answering(new[] { new { id, group = "library", value = 1, tier = 0, goals = new[] { 5 } } }).MedalsAsync(Token);
        var general = await Answering(new[] { new { id, value = 1, tier = 0, earnedXp = 0, totalXp = 0, goals = Array.Empty<object>() } })
            .GeneralAchievementsAsync(Token);

        Assert.Equal(kept is null ? [] : new[] { kept }, medals.Select(medal => medal.Id));
        Assert.Equal(kept is null ? [] : new[] { kept }, general.Select(found => found.Id));
    }

    [Fact]
    public async Task A_long_id_is_cut()
    {
        var medals = await Answering(new[] { new { id = new string('a', 300), group = "library", value = 1, tier = 0, goals = new[] { 5 } } })
            .MedalsAsync(Token);

        Assert.InRange(Assert.Single(medals).Id.Length, 1, 64);
    }

    [Fact]
    public async Task The_number_of_the_account_can_be_read_while_the_disk_is_written()
    {
        using var data = new TemporaryData();
        var cache = new LibraryCache(data.Folder, new MemoryLog());
        using var games = new HeldGames();
        var library = new LibrarySnapshot(DateTimeOffset.UnixEpoch, null, new SiteProgress(0, 1, 0, 1, 0), games, [], []);
        var writing = Task.Run(() => cache.Save(library, 0), Token);
        Assert.True(games.Writing.Wait(TimeSpan.FromSeconds(10), Token));

        var asked = Task.Run(() => cache.Generation, Token);
        var answered = await Task.WhenAny(asked, Task.Delay(TimeSpan.FromSeconds(5), Token)) == asked;
        games.Release.Set();
        await writing;

        Assert.True(answered);
    }

    [Fact]
    public async Task A_cover_that_waited_for_another_is_not_kept_after_clearing()
    {
        const string cover = "https://images.igdb.com/igdb/image/upload/t_cover_big_2x/co5.jpg";
        using var data = new TemporaryData();
        using var handler = new HeldPictures();
        var cache = new CoverCache(data.Folder, handler, new ManualClock(), new MemoryLog());
        var first = cache.GetAsync(cover, Token);
        var second = cache.GetAsync(cover, Token);
        await handler.Asked.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);

        Assert.True(cache.Clear());
        handler.Answer.SetResult();

        Assert.Null(await first);
        Assert.Null(await second);
        Assert.Empty(data.Files);
    }

    private sealed class HeldPictures : HttpMessageHandler
    {
        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Asked.TrySetResult();
            await Answer.Task.WaitAsync(cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent([1, 2, 3]) };
        }
    }

    // Holds whoever goes through the games, as a slow disk holds whoever writes them.
    private sealed class HeldGames : IReadOnlyList<SiteGame>, IDisposable
    {
        public ManualResetEventSlim Writing { get; } = new();

        public ManualResetEventSlim Release { get; } = new();

        public int Count => 0;

        public SiteGame this[int index] => throw new ArgumentOutOfRangeException(nameof(index));

        public IEnumerator<SiteGame> GetEnumerator()
        {
            Writing.Set();
            Release.Wait(TimeSpan.FromSeconds(20));
            return Enumerable.Empty<SiteGame>().GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public void Dispose()
        {
            Writing.Dispose();
            Release.Dispose();
        }
    }
}
