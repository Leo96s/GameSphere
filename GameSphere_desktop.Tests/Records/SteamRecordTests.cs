using GameSphere_desktop.Discovery;
using GameSphere_desktop.Records;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Stores;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.Records;

/// <summary>The record of achievements that a game keeps on the PC. Every sample here is made up.</summary>
public sealed class SteamRecordTests : IDisposable
{
    private const int App = 990_001;
    private readonly string _root = Directory.CreateTempSubdirectory("gs-records-").FullName;
    private readonly SilentLog _log = new();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string Write(string relative, string content)
    {
        var path = Path.Combine([_root, .. relative.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public void Only_what_clearly_says_that_it_was_earned_counts()
    {
        var ini = Write("a.ini", "; made up\r\n[ONE]\r\nAchieved=1\r\nUnlockTime=1600000000\r\n[TWO]\r\nAchieved=0\r\n[THREE]\r\nAchieved=true\r\n[Index]\r\nCount=3\r\n");
        var json = Write("b.json", """{"ONE":{"earned":true,"earned_time":1600000000},"TWO":{"earned":false},"THREE":{"earned":1},"FOUR":"yes","FIVE":{"earned":true}}""");

        Assert.Equal(
            [new RecordedAchievement("ONE", DateTimeOffset.FromUnixTimeSeconds(1_600_000_000))], RecordFile.Read(ini, _log));
        Assert.Equal(["ONE", "FIVE"], RecordFile.Read(json, _log)!.Select(found => found.Name));
        Assert.Null(RecordFile.Read(json, _log)![1].UnlockedAt);
    }

    [Theory]
    [InlineData("a.ini", "[ONE]\nAchieved=1\n[TW")]
    [InlineData("a.ini", "[ONE]\nAchieved=1\nwhat is this\n")]
    [InlineData("a.ini", "[ONE]\nAchieved=1\n[ONE]\nAchieved=0\n")]
    [InlineData("a.ini", "Achieved=1\n")]
    [InlineData("a.ini", "")]
    [InlineData("a.json", """{"ONE":{"earned":true}""")]
    [InlineData("a.json", """[{"earned":true}]""")]
    public void A_strange_or_cut_file_gives_nothing(string name, string content) =>
        Assert.Null(RecordFile.Read(Write(name, content), _log));

    [Fact]
    public void A_file_too_big_or_held_by_the_game_gives_nothing_and_is_read_next_time()
    {
        Assert.Null(RecordFile.Read(Write("big.ini", "[ONE]\nAchieved=1\n;" + new string('x', 1024 * 1024)), _log));

        var held = Write("held.ini", "[ONE]\nAchieved=1\n");
        using (new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.Null(RecordFile.Read(held, _log));
        }

        Assert.Single(RecordFile.Read(held, _log)!);
    }

    [Fact]
    public void Only_the_fixed_places_of_that_number_are_looked_at()
    {
        var wanted = new[]
        {
            Write($"drive_c/users/Public/Documents/Steam/Some/{App}/achievements.ini", "x"),
            Write($"drive_c/users/steamuser/AppData/Roaming/Some/{App}/achievements.json", "x"),
            Write($"drive_c/users/steamuser/AppData/Roaming/Other/{App}/achievements.ini", "x"),
        };
        Write($"drive_c/users/steamuser/AppData/Roaming/Some/{App + 1}/achievements.ini", "x");
        Write($"drive_c/users/steamuser/AppData/Roaming/Some/deeper/{App}/achievements.ini", "x");
        Write($"drive_c/users/Public/Documents/Steam/{App}/achievements.ini", "x");
        Write($"drive_c/users/Public/Documents/Steam/Some/{App}/achievements.json", "x");
        Write($"outside/{App}/achievements.ini", "x");
        Directory.CreateSymbolicLink(
            Path.Combine(_root, "drive_c", "users", "steamuser", "AppData", "Roaming", "Link"), Path.Combine(_root, "outside"));

        var found = RecordPlaces.InDrive(Path.Combine(_root, "drive_c"), App, _log);

        Assert.Equal(wanted.Order(), found.Order());
    }

    [Fact]
    public async Task Sends_only_what_changed_and_nothing_while_paused_or_not_linked()
    {
        var folder = Path.Combine(_root, "game");
        Write("game/steam_appid.txt", $"{App}");
        var record = Write($"roaming/Some/{App}/achievements.ini", "[ONE]\nAchieved=1\n");
        var state = new LocalState(new DataFolder(_root), _log);
        var game = new LocalGame(Guid.NewGuid(), "Made up", GameStore.Folder, folder, null, null, false, LocalGameStatus.InLibrary)
        {
            GameId = 7, IsValidated = true,
        };
        var site = new FakeStoreSite();
        var records = new SteamRecords(
            new FakePlaces(), () => [], new RecordFolders(null, Path.Combine(_root, "roaming"), null), _log);
        var won = new List<Guid>();
        var paused = false;
        var sync = new SteamRecordSync(
            () => site, records, () => [game], state, _log, () => paused, _ => { }, (id, _) => won.Add(id), () => { },
            new WorkInProgress());
        using var link = new CancellationTokenSource();

        await sync.UpdateAsync();
        sync.Activate(link.Token);
        paused = true;
        await sync.UpdateAsync();
        Assert.Empty(site.Asked);

        paused = false;
        await sync.UpdateAsync();
        await sync.UpdateAsync();
        Assert.Equal([$"record 7 {App} ONE"], site.Asked);
        Assert.Equal([game.Id], won);

        File.WriteAllText(record, "[ONE]\nAchieved=1\n[TWO]\nAchieved=1\n");
        await sync.UpdateAsync();
        Assert.Equal($"record 7 {App} ONE,TWO", site.Asked[^1]);
    }

    [Fact]
    public async Task Each_opening_and_each_new_link_send_once_again_and_nothing_of_it_stays_on_disk()
    {
        Write("game/steam_appid.txt", $"{App}");
        Write($"roaming/Some/{App}/achievements.ini", "[ONE]\nAchieved=1\n");
        var (state, game) = await LibraryAsync();
        var site = new FakeStoreSite();
        var refuses = true;
        site.Before = _ => refuses
            ? Task.FromException(new ApiException(ApiFailure.Rejected, "steam_app_mismatch"))
            : Task.CompletedTask;
        using var link = new CancellationTokenSource();
        var first = Sync(site, state, link.Token);

        await first.UpdateAsync();
        await first.UpdateAsync();
        Assert.Single(site.Asked);

        // The page was corrected on the site: a refusal lasts only until the app closes.
        refuses = false;
        state.Save();
        var again = new LocalState(new DataFolder(_root), _log);
        var second = Sync(site, again, link.Token);
        await second.UpdateAsync();
        await second.UpdateAsync();
        Assert.Equal(2, site.Asked.Count);
        again.Save();
        Assert.DoesNotContain("\"records\"", File.ReadAllText(Directory.GetFiles(_root, "state.json").Single()), StringComparison.OrdinalIgnoreCase);

        second.Activate(link.Token);
        await second.UpdateAsync();
        Assert.Equal(3, site.Asked.Count);
    }

    [Theory]
    [InlineData(500, null, 300)]
    [InlineData(429, 420, 420)]
    public async Task A_record_that_the_site_failed_goes_again_at_the_normal_pace(int status, int? asked, int seconds)
    {
        Write("game/steam_appid.txt", $"{App}");
        Write($"roaming/Some/{App}/achievements.ini", "[ONE]\nAchieved=1\n");
        var (state, _) = await LibraryAsync();
        var site = new FakeStoreSite();
        var fails = true;
        site.Before = _ => fails
            ? Task.FromException(new ApiException(
                status == 429 ? ApiFailure.Limited : ApiFailure.Server, status: status,
                retryAfter: asked is { } wait ? TimeSpan.FromSeconds(wait) : null))
            : Task.CompletedTask;
        var clock = new Sync.ManualClock { SkipsWaits = false };
        using var link = new CancellationTokenSource();
        var records = new SteamRecords(
            new FakePlaces(), () => [], new RecordFolders(null, Path.Combine(_root, "roaming"), null), _log);
        var sync = new SteamRecordSync(
            () => site, records, () => state.Games, state, _log, () => false, _ => { }, (_, _) => { }, () => { }, new WorkInProgress(),
            clock);
        sync.Activate(link.Token);
        await sync.UpdateAsync();
        fails = false;

        clock.Advance(TimeSpan.FromSeconds(seconds - 1));
        Assert.Single(site.Asked);
        clock.Advance(TimeSpan.FromSeconds(1));

        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (site.Asked.Count < 2)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10));
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task A_state_file_with_what_was_sent_before_still_opens()
    {
        var (state, _) = await LibraryAsync();
        state.Save();
        var file = Directory.GetFiles(_root, "state.json").Single();
        var text = File.ReadAllText(file);
        File.WriteAllText(file, text.TrimEnd()[..^1] + ",\"stores\": {\"records\": [{\"gameId\": 7, \"steamAppId\": 1, \"hash\": \"AB\"}]}}");

        Assert.Single(new LocalState(new DataFolder(_root), _log).Games);
    }

    [Fact]
    public async Task The_number_further_in_is_found_while_open_kept_and_forgotten_with_its_file()
    {
        var launcher = Write("game/launcher.exe", "x");
        var program = Write("game/bin/x64/run.exe", "x");
        var number = Write("game/bin/x64/steam_appid.txt", $"{App}");
        Write($"roaming/Some/{App}/achievements.ini", "[ONE]\nAchieved=1\n");
        var (state, game) = await LibraryAsync();
        var site = new FakeStoreSite();
        using var link = new CancellationTokenSource();
        var sync = Sync(site, state, link.Token);

        sync.Note(game, [new RunningProgram(1, launcher, [launcher])]);
        sync.Note(game, [new RunningProgram(1, launcher, [launcher]), new RunningProgram(2, program, [program])]);

        var reopened = new LocalState(new DataFolder(_root), _log);
        await Sync(site, reopened, link.Token).UpdateAsync();
        Assert.Single(site.Asked);

        File.Delete(number);
        await Sync(site, reopened, link.Token).UpdateAsync();
        Assert.Single(site.Asked);
        Assert.Null(reopened.Games.Single().RecordNumber);
    }

    [Theory]
    [InlineData("""{"ONE":{"earned":true},"ONE":{"earned":false}}""")]
    [InlineData("""{"ONE":{"earned":false,"earned":true}}""")]
    public void The_same_key_twice_is_a_strange_file(string content) =>
        Assert.Null(RecordFile.Read(Write("a.json", content), _log));

    [Fact]
    public void A_blank_name_is_not_a_name()
    {
        Assert.Empty(RecordFile.Read(Write("a.ini", "[ ]\nAchieved=1\n[]\nAchieved=1\n"), _log)!);
        Assert.Empty(RecordFile.Read(Write("a.json", """{"  ":{"earned":true},"":{"earned":true}}"""), _log)!);
    }

    [Fact]
    public async Task A_broken_name_stops_neither_its_file_nor_the_other_games()
    {
        Write("game/steam_appid.txt", $"{App}");
        Write($"roaming/Some/{App}/achievements.json", "{\"\\ud800\":{\"earned\":true},\"ONE\":{\"earned\":true}}");
        var (state, _) = await LibraryAsync();
        var site = new FakeStoreSite();
        using var link = new CancellationTokenSource();

        await Sync(site, state, link.Token).UpdateAsync();

        Assert.Contains("ONE", Assert.Single(site.Asked));
    }

    [Fact]
    public async Task A_program_added_to_steam_is_read_though_its_store_is_steam()
    {
        var program = Write("game/run.exe", "x");
        Write("game/steam_appid.txt", $"{App}");
        Write($"roaming/Some/{App}/achievements.ini", "[ONE]\nAchieved=1\n");
        var game = new LocalGame(Guid.NewGuid(), "Made up", GameStore.Steam, program, null, null, false, LocalGameStatus.InLibrary)
        {
            GameId = 7, IsProgram = true, Shortcut = new SteamShortcut(3_000_000_000, program),
        };
        var records = new SteamRecords(
            new FakePlaces(), () => [], new RecordFolders(null, Path.Combine(_root, "roaming"), null), _log);

        Assert.Single(records.Read([game], TestContext.Current.CancellationToken));
        await Task.CompletedTask;
    }

    [Fact(Timeout = 10_000)]
    public async Task A_named_pipe_in_the_place_of_a_record_does_not_hang()
    {
        Assert.SkipUnless(OperatingSystem.IsLinux(), "Windows folders cannot have named pipes.");
        var pipe = Path.Combine(_root, "achievements.ini");
        using (var process = System.Diagnostics.Process.Start("mkfifo", [pipe]))
        {
            await process.WaitForExitAsync(TestContext.Current.CancellationToken);
        }

        var read = await Task.Run(() => RecordFile.Read(pipe, _log), TestContext.Current.CancellationToken)
            .WaitAsync(TimeSpan.FromSeconds(8), TestContext.Current.CancellationToken);

        Assert.Null(read);
    }

    private async Task<(LocalState State, Guid Game)> LibraryAsync()
    {
        var state = new LocalState(new DataFolder(_root), _log);
        var library = new FakeLibrary();
        library.Known("Made Up", 5);
        state.Merge([new FoundGame("Made Up", GameStore.Gog, Path.Combine(_root, "game"), null, null, false)]);
        await library.Importer(state, _log).RunAsync(TestContext.Current.CancellationToken);
        return (state, state.Games.Single().Id);
    }

    private SteamRecordSync Sync(FakeStoreSite site, LocalState state, CancellationToken link)
    {
        var records = new SteamRecords(
            new FakePlaces(), () => [], new RecordFolders(null, Path.Combine(_root, "roaming"), null), _log);
        var sync = new SteamRecordSync(
            () => site, records, () => state.Games, state, _log, () => false, _ => { }, (_, _) => { }, () => { }, new WorkInProgress());
        sync.Activate(link);
        return sync;
    }

    private sealed class SilentLog : IErrorLog
    {
        public void Write(string source, Exception exception)
        {
        }
    }
}
