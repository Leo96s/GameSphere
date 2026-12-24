using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

public sealed class LibraryCacheTests : IDisposable
{
    private static readonly string CoverId = new('a', 32);
    private readonly TemporaryData _data = new();
    private readonly MemoryLog _log = new();

    public void Dispose() => _data.Dispose();

    private LibraryCache Cache() => new(_data.Folder, _log);

    private string Root => _data.Folder.FilePath("library-cache");

    private static LibrarySnapshot Library(params SiteGame[] games) => new(
        new DateTimeOffset(2026, 12, 24, 0, 0, 0, TimeSpan.Zero), new SiteAccount("Rita", null), new SiteProgress(1, 1, 1, 1, 0),
        games, [], []);

    private static GameSnapshot Page(int id) => new(
        DateTimeOffset.UnixEpoch, FakeSite.Game(id), new SiteGameAchievements(0, 0, []), []);

    [Fact]
    public void What_was_kept_comes_back_after_the_app_restarts_and_only_the_person_can_read_it()
    {
        var cache = Cache();
        cache.Save(Library(FakeSite.Game(1)), cache.Generation);
        cache.SaveGame(Page(1), cache.Generation);

        Assert.Equal("Celeste", Assert.Single(Cache().Load()!.Games).Title);
        Assert.Equal("Rita", Cache().Load()!.Account!.FirstName);
        Assert.Equal(1, Cache().LoadGame(1)!.Game.Id);
        Assert.Null(Cache().LoadGame(2));
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Root));
            foreach (var file in Directory.GetFiles(Root))
            {
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
            }
        }
    }

    [Theory]
    [InlineData("{ half")]
    [InlineData("""{"version":99,"value":null}""")]
    [InlineData("""{"version":1,"value":{"games":null}}""")]
    public void A_file_that_cannot_be_used_is_set_aside(string content)
    {
        var cache = Cache();
        cache.Save(Library(), cache.Generation);
        File.WriteAllText(Path.Combine(Root, "library.json"), content);

        Assert.Null(Cache().Load());

        Assert.Equal(content, File.ReadAllText(Path.Combine(Root, "library.json.bad")));
        Assert.NotEmpty(_log.Entries);
    }

    [Fact]
    public void Clearing_deletes_everything_and_drops_what_was_being_written_before()
    {
        var cache = Cache();
        var before = cache.Generation;
        cache.Save(Library(FakeSite.Game(1)), before);
        cache.SaveCover(CoverId, [1], before);

        Assert.True(cache.Clear());
        cache.Save(Library(FakeSite.Game(1)), before);
        cache.SaveGame(Page(1), before);
        Assert.Null(cache.SaveCover(CoverId, [1], before));

        Assert.False(Directory.Exists(Root));
        Assert.True(cache.Clear());
    }

    [Fact]
    public void A_game_that_left_the_library_takes_its_page_and_cover()
    {
        var cache = Cache();
        cache.Save(Library(FakeSite.Game(1, coverUrl: $"/library/1/cover/{CoverId}"), FakeSite.Game(2)), cache.Generation);
        cache.SaveGame(Page(1), cache.Generation);
        cache.SaveGame(Page(2), cache.Generation);
        Assert.NotNull(cache.SaveCover(CoverId, [1], cache.Generation));

        cache.Save(Library(FakeSite.Game(2)), cache.Generation);

        Assert.Null(cache.LoadGame(1));
        Assert.NotNull(cache.LoadGame(2));
        Assert.Null(cache.CoverPath(CoverId));
    }
}
