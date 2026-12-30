using System.Text;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Records;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.Stores;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.ViewModels;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Records;

/// <summary>Cases taken from the contract of PR 8A, part D. Every name and path is made up.</summary>
public sealed class SteamRecordIndependentTests : IDisposable
{
    private const int App = 990_101;
    private const string One = "[ONE]\nAchieved=1\nUnlockTime=1600000000\n";
    private readonly string _root = Directory.CreateTempSubdirectory("gs-records-i-").FullName;
    private readonly MemoryLog _log = new();

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string At(string relative) => Path.Combine([_root, .. relative.Split('/')]);

    private string Write(string relative, string content, Encoding? encoding = null)
    {
        var path = At(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, encoding ?? new UTF8Encoding(false));
        return path;
    }

    private SteamRecords Records(RecordFolders? folders = null) => new(
        new FakePlaces(new SearchPlace(At("home"), PlaceKind.Home)), () => [],
        folders ?? new RecordFolders(At("win/public"), At("win/roaming"), null), _log);

    private static LocalGame Game(string path, GameStore store = GameStore.Folder, int number = 7, string title = "Made Up") =>
        new(Guid.NewGuid(), title, store, path, null, null, false, LocalGameStatus.InLibrary) { GameId = number };

    private static string[] Names(IReadOnlyList<GameRecord> records) =>
        [.. records.SelectMany(record => record.Achievements).Select(found => found.Name)];

    private LocalGame WindowsGame(string record = One)
    {
        Write("games/mine/steam_appid.txt", $"{App}");
        Write($"win/roaming/Vendor/{App}/achievements.ini", record);
        return Game(At("games/mine"));
    }

    // D.1: a shortcut is not a game that comes from Steam, and its prefix can be in any library.
    [Fact]
    public void A_shortcut_found_by_the_search_has_the_record_of_its_proton_prefix_in_a_second_library()
    {
        const uint id = 3_000_000_000;
        var program = Write("home/games/mine/run.exe", "x");
        Write("home/games/mine/steam_appid.txt", $"{App}");
        Directory.CreateDirectory(At("home/.local/share/Steam/steamapps"));
        Write("home/.local/share/Steam/steamapps/libraryfolders.vdf", SteamFiles.Libraries(At("second")));
        Write($"second/steamapps/compatdata/{id}/pfx/drive_c/users/steamuser/AppData/Roaming/Vendor/{App}/achievements.ini", One);
        Directory.CreateDirectory(At("second/steamapps"));
        // As SteamSource gives a shortcut: GameStore.Steam, no Steam number, with its shortcut.
        var game = Game(program, GameStore.Steam) with { IsProgram = true, Shortcut = new SteamShortcut(id, program) };

        Assert.Equal(["ONE"], Names(Records(new RecordFolders(null, null, At("home"))).Read([game], CancellationToken.None)));
    }

    // The same, without the store that the search gives, to see the rest of the path by itself.
    [Fact]
    public void The_prefix_of_a_shortcut_is_found_in_a_second_library_when_the_store_does_not_stop_it()
    {
        const uint id = 3_000_000_000;
        var program = Write("home/games/mine/run.exe", "x");
        Write("home/games/mine/steam_appid.txt", $"{App}");
        Write("home/.local/share/Steam/steamapps/libraryfolders.vdf", SteamFiles.Libraries(At("second")));
        Write($"second/steamapps/compatdata/{id}/pfx/drive_c/users/steamuser/AppData/Roaming/Vendor/{App}/achievements.ini", One);
        var game = Game(program) with { IsProgram = true, Shortcut = new SteamShortcut(id, program) };

        Assert.Equal(["ONE"], Names(Records(new RecordFolders(null, null, At("home"))).Read([game], CancellationToken.None)));
    }

    [Theory]
    [InlineData(GameStore.Epic, "pfx/drive_c")]
    [InlineData(GameStore.Gog, "drive_c")]
    public void A_heroic_game_has_the_record_of_its_prefix(GameStore store, string drive)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Only the games of Linux have prefixes.");
        Write("games/mine/steam_appid.txt", $"{App}");
        Write("home/.config/heroic/config.json", $$"""{"defaultSettings":{"winePrefix":"{{At("home/general")}}"},"version":"v0"}""");
        Write("home/.config/heroic/GamesConfig/Sugar.json", $$"""{"Sugar":{"winePrefix":"{{At("prefix")}}"},"version":"v0"}""");
        Write($"prefix/{drive}/users/Public/Documents/Steam/Vendor/{App}/achievements.ini", One);
        var game = Game(At("games/mine"), store) with { Heroic = new HeroicGame(HeroicRunner.Legendary, "Sugar") };

        Assert.Equal(["ONE"], Names(Records(new RecordFolders(null, null, At("home"))).Read([game], CancellationToken.None)));
    }

    [Theory]
    [InlineData(GameStore.Folder)]
    [InlineData(GameStore.Epic)]
    public void The_number_in_a_subfolder_is_known_while_the_game_is_open(GameStore store)
    {
        Write("games/mine/Binaries/Win64/steam_appid.txt", $"{App}");
        var program = Write("games/mine/Binaries/Win64/run.exe", "x");
        Write($"win/roaming/Vendor/{App}/achievements.ini", One);
        var game = Game(At("games/mine"), store);
        var records = Records();

        // As Wine opens it on Linux.
        records.Note(game, [OperatingSystem.IsWindows()
            ? new RunningProgram(1, program, [program])
            : new RunningProgram(1, "/usr/bin/wine", ["wine", "Z:" + program.Replace('/', '\\')])]);

        Assert.Equal(["ONE"], Names(records.Read([game], CancellationToken.None)));
    }

    // D.4: read also when the app opens; no connection at the close leaves it for next time.
    [Fact]
    public void The_number_in_a_subfolder_is_still_known_after_the_app_starts_again()
    {
        Write("games/mine/Binaries/Win64/steam_appid.txt", $"{App}");
        var program = Write("games/mine/Binaries/Win64/run.exe", "x");
        Write($"win/roaming/Vendor/{App}/achievements.ini", One);
        var game = Game(At("games/mine"));
        Records().Note(game, [new RunningProgram(1, program, [program])]);

        Assert.Equal(["ONE"], Names(Records().Read([game], CancellationToken.None)));
    }

    [Fact]
    public void The_number_480_and_a_game_of_steam_are_never_read()
    {
        Write("games/example/steam_appid.txt", "480");
        Write("win/roaming/Vendor/480/achievements.ini", One);
        var real = WindowsGame() with { Store = GameStore.Steam, SteamAppId = App };

        Assert.Empty(Records().Read([Game(At("games/example")), real], CancellationToken.None));
        // Also an external copy of a game that this PC has from Steam.
        Assert.Empty(Records().Read([WindowsGame(), real], CancellationToken.None));
    }

    [Fact]
    public void Only_games_confirmed_in_the_library_are_read()
    {
        var game = WindowsGame();

        Assert.Empty(Records().Read([game with { GameId = null }], CancellationToken.None));
        Assert.Empty(Records().Read([game with { Status = LocalGameStatus.Skipped }], CancellationToken.None));
        Assert.Single(Records().Read([game], CancellationToken.None));
    }

    [Fact]
    public void Two_vendors_with_the_same_number_are_one_list_without_repeats()
    {
        var game = WindowsGame("[ONE]\nAchieved=1\nUnlockTime=1700000000\n[TWO]\nAchieved=1\n");
        Write($"win/public/Steam/Other/{App}/achievements.ini", One);

        var found = Assert.Single(Records().Read([game], CancellationToken.None)).Achievements;

        Assert.Equal(["ONE", "TWO"], found.Select(item => item.Name));
        Assert.Equal(1_600_000_000, found[0].UnlockedAt!.Value.ToUnixTimeSeconds());
    }

    [Fact]
    public void Folder_names_of_a_prefix_match_in_any_case()
    {
        Write($"drive_c/Users/public/documents/steam/Vendor/{App}/Achievements.INI", One);
        Write($"drive_c/Users/steamuser/appdata/roaming/Vendor/{App}/achievements.JSON", "{}");

        Assert.Equal(2, RecordPlaces.InDrive(At("drive_c"), App, _log).Count());
    }

    [Theory]
    [InlineData("drive_c/users")]
    [InlineData("drive_c/users/steamuser")]
    [InlineData("drive_c/users/steamuser/AppData/Roaming")]
    [InlineData("drive_c/users/steamuser/AppData/Roaming/Vendor")]
    [InlineData("drive_c/users/steamuser/AppData/Roaming/Vendor/990101")]
    [InlineData("drive_c/users/steamuser/AppData/Roaming/Vendor/990101/achievements.ini")]
    public void A_link_that_leaves_the_prefix_is_not_followed(string linked)
    {
        const string whole = "drive_c/users/steamuser/AppData/Roaming/Vendor/990101/achievements.ini";
        var rest = whole[linked.Length..].TrimStart('/');
        var outside = At("outside/target");
        var link = At(linked);
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        if (rest.Length == 0)
        {
            File.CreateSymbolicLink(link, Write("outside/target", One));
        }
        else
        {
            Write("outside/target/" + rest, One);
            Directory.CreateSymbolicLink(link, outside);
        }

        Assert.Empty(RecordPlaces.InDrive(At("drive_c"), App, _log));
    }

    [Theory]
    [InlineData("\uFEFF[ONE]\r\nAchieved=1\r\nUnlockTime=1600000000\r\n")]
    [InlineData("[ONE]\r\n Achieved = 1 \r\nunlocktime=1600000000\r\n")]
    public void An_ini_with_a_mark_or_windows_lines_is_read(string content)
    {
        var found = Assert.Single(RecordFile.Read(Write("a.ini", content), _log)!);

        Assert.Equal(("ONE", 1_600_000_000L), (found.Name, found.UnlockedAt!.Value.ToUnixTimeSeconds()));
    }

    [Fact]
    public void An_utf16_file_gives_the_right_names_or_nothing()
    {
        var found = RecordFile.Read(Write("a.ini", One, Encoding.Unicode), _log);

        Assert.True(found is null || found.All(item => item.Name == "ONE"));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("")]
    [InlineData("soon")]
    [InlineData("999999999999999999999")]
    public void A_time_that_says_nothing_keeps_the_achievement_without_date(string time)
    {
        var found = Assert.Single(RecordFile.Read(Write("a.ini", $"[ONE]\nAchieved=1\nUnlockTime={time}\n"), _log)!);

        Assert.Null(found.UnlockedAt);
    }

    [Fact]
    public void A_time_in_milliseconds_or_in_the_future_does_not_break_the_reading()
    {
        var found = RecordFile.Read(Write("a.ini", "[ONE]\nAchieved=1\nUnlockTime=1600000000000\n[TWO]\nAchieved=1\nUnlockTime=4102444800\n"), _log)!;

        Assert.Equal(2, found.Count);
    }

    [Theory]
    [InlineData("""{"ONE":{"earned":"true"},"TWO":{"Earned":1},"THREE":true,"FOUR":[{"earned":true}],"FIVE":{"inner":{"earned":true}},"SIX":null}""")]
    [InlineData("""{"list":{"ONE":{"earned":true}}}""")]
    [InlineData("null")]
    [InlineData("{\"ONE\":{\"earned\":true,")]
    public void A_json_that_does_not_say_clearly_earns_nothing(string content) =>
        Assert.Empty(RecordFile.Read(Write("a.json", content), _log) ?? []);

    [Fact]
    public void A_very_deep_json_gives_nothing_without_failing() => Assert.Null(RecordFile.Read(
        Write("a.json", string.Concat(Enumerable.Repeat("{\"a\":", 10_000)) + "1" + new string('}', 10_000)), _log));

    [Theory]
    [InlineData(1024 * 1024, true)]
    [InlineData(1024 * 1024 + 1, false)]
    public void One_megabyte_is_the_limit(int size, bool isRead)
    {
        const string start = "[ONE]\nAchieved=1\n;";

        var found = RecordFile.Read(Write("a.ini", start + new string('x', size - start.Length)), _log);

        Assert.Equal(isRead, found is not null);
    }

    [Fact]
    public void Nothing_of_a_record_or_its_path_goes_to_the_log_and_the_file_is_not_changed()
    {
        var path = Write("secretfolder/a.ini", "[SECRETNAME]\nAchieved=1\nsecret line\n");
        var written = File.GetLastWriteTimeUtc(path);

        Assert.Null(RecordFile.Read(path, _log));

        Assert.All(_log.Entries, entry => Assert.DoesNotContain("secret", entry.Error.ToString(), StringComparison.OrdinalIgnoreCase));
        Assert.Equal(written, File.GetLastWriteTimeUtc(path));
    }
}
