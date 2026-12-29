using GameSphere_desktop.Discovery;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Discovery;

/// <summary>Games added to Steam from outside it: what they are, and when they are a game already found.</summary>
public sealed class SteamShortcutTests : DiscoveryTest
{
    private const string Steam = "home/.local/share/Steam/";
    private const string Config = Steam + "userdata/1/config/";
    // Above the largest number with sign, so that Steam writes it as negative.
    private const uint Id = 3_000_000_000;
    private static readonly int Signed = unchecked((int)Id);

    public SteamShortcutTests() => Folder(Steam + "steamapps");

    private IReadOnlyList<FoundGame> Read() => Search(new SteamSource(Log), Home);

    private void Shortcuts(params (int? Id, string Name, string Program)[] shortcuts)
        => Write(Config + "shortcuts.vdf", SteamFiles.ShortcutsWithIds(shortcuts));

    [Fact]
    public void A_shortcut_keeps_its_number_without_sign_and_its_program()
    {
        var program = Program("home/games/run.exe");
        Shortcuts((Signed, "Mine", program));

        Assert.Equal(new SteamShortcut(Id, program), Assert.Single(Read()).Shortcut);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void A_shortcut_without_a_number_is_as_before(int? id)
    {
        Shortcuts((id, "Mine", Program("home/games/run.exe")));
        Write(Config + "localconfig.vdf", SteamFiles.AppTimes((0, 50)));

        var game = Assert.Single(Read());

        Assert.Null(game.Shortcut);
        Assert.Null(game.Minutes);
    }

    [Theory]
    [InlineData(70, 0, 70)]
    [InlineData(0, 80, 80)]
    [InlineData(70, 80, 80)]
    [InlineData(90, 80, 90)]
    [InlineData(0, 0, null)]
    public void The_time_of_a_shortcut_is_the_most_of_its_number_with_and_without_sign(int signed, int unsigned, int? expected)
    {
        Shortcuts((Signed, "Mine", Program("home/games/run.exe")));
        Write(Config + "localconfig.vdf", SteamFiles.AppTimes((Signed, signed), (Id, unsigned), (620, 999)));

        Assert.Equal(expected, Assert.Single(Read()).Minutes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_shortcut_inside_the_folder_of_a_game_is_that_game_in_any_order(bool isShortcutFirst)
    {
        var folder = Folder("disk/Games/Rocket");
        var shortcut = Shortcut("Game.exe", Program("disk/Games/Rocket/bin/x64/Game.exe"), minutes: 40);
        var game = new FoundGame("Rocket", GameStore.Epic, folder, null, 10, false);

        var found = Assert.Single(Merge(isShortcutFirst ? [shortcut, game] : [game, shortcut]));

        Assert.Equal((GameStore.Epic, folder, false, 10), (found.Store, found.Path, found.IsProgram, found.Minutes));
        Assert.Equal(shortcut.Shortcut, found.Shortcut);
    }

    [Fact]
    public void The_folder_counts_before_the_title_and_the_most_specific_one_wins()
    {
        var outer = new FoundGame("Outer", GameStore.Gog, Folder("disk/Outer"), null, null, false);
        var inner = new FoundGame("Inner", GameStore.Gog, Folder("disk/Outer/Inner"), null, null, false);
        var named = new FoundGame("Named", GameStore.Gog, Folder("disk/Named"), null, null, false);
        var shortcut = Shortcut("Named", Program("disk/Outer/Inner/run.exe"));

        var found = Merge([shortcut, outer, inner, named]);

        Assert.Equal(["Inner"], Titles(found.Where(game => game.Shortcut is not null)));
        Assert.Equal(3, found.Count);
    }

    [Fact]
    public void Two_programs_in_one_folder_are_of_no_game()
    {
        var game = new FoundGame("Rocket", GameStore.Gog, Folder("disk/Rocket"), null, null, false);

        var found = Merge(
            [game, Shortcut("One", Program("disk/Rocket/one.exe")), Shortcut("Two", Program("disk/Rocket/two.exe"))]);

        Assert.Equal(["One", "Rocket", "Two"], Titles(found));
        Assert.Null(found.Single(item => item.Title == "Rocket").Shortcut);
    }

    [Fact]
    public void Two_numbers_of_one_program_in_a_folder_are_of_no_game()
    {
        var game = new FoundGame("Rocket", GameStore.Gog, Folder("disk/Rocket"), null, null, false);
        var program = Program("disk/Rocket/emulator.exe");
        var other = Shortcut("Two", program) with { Shortcut = new SteamShortcut(8, program) };

        var found = Merge([game, Shortcut("One", program), other]);

        Assert.Null(found.Single(item => item.Title == "Rocket").Shortcut);
        Assert.Equal(3, found.Count);
    }

    [Theory]
    [InlineData(true, false, 90)]
    [InlineData(false, false, null)]
    [InlineData(true, true, null)]
    public void Hours_need_the_number_and_the_program_of_now_and_one_game_only(bool isSameProgram, bool isHeldTwice, int? expected)
    {
        var program = Program("disk/games/run.exe");
        Shortcuts((Signed, "Mine", isSameProgram ? program : Program("disk/games/other.exe")));
        Write(Config + "localconfig.vdf", SteamFiles.AppTimes((Id, 90)));
        var game = new LocalGame(Guid.NewGuid(), "Mine", GameStore.Steam, program, null, null, false, LocalGameStatus.InLibrary)
        {
            IsProgram = true,
            GameId = 3,
            Shortcut = new SteamShortcut(Id, program),
        };
        LocalGame[] games = isHeldTwice ? [game, game with { Id = Guid.NewGuid(), GameId = 4 }] : [game];

        var times = new SteamShortcutHours(new FixedPlaces([Home]), () => [], Log).Read(games, Token);

        Assert.Equal(expected, times.Count == 0 ? null : Assert.Single(times).Own);
    }

    [Theory]
    [InlineData("flatpak")]
    [InlineData("Launcher.exe")]
    [InlineData("wine64")]
    public void A_shared_program_or_a_launcher_is_of_no_folder(string name)
    {
        var game = new FoundGame("Rocket", GameStore.Gog, Folder("disk/Rocket"), null, null, false);

        Assert.Equal(2, Merge([game, Shortcut("Other", Program("disk/Rocket/" + name))]).Count);
    }

    [Fact]
    public void A_shortcut_with_the_title_of_a_game_never_replaces_its_folder()
    {
        var game = new FoundGame("Rocket", GameStore.Steam, Folder("disk/Rocket"), 10, 5, false);
        var shortcut = Shortcut("Rocket", Program("disk/Elsewhere/run.exe"), minutes: 90);

        var found = Assert.Single(Merge([shortcut, game]));

        Assert.Equal((game.Path, false, 5), (found.Path, found.IsProgram, found.Minutes));
        Assert.Equal(shortcut.Shortcut, found.Shortcut);
    }

    [Theory]
    [InlineData("620", 620)]
    [InlineData(" 620\r\n", 620)]
    [InlineData("\uFEFF620\0", 620)]
    [InlineData("2147483647", int.MaxValue)]
    [InlineData("480", null)]
    [InlineData("0", null)]
    [InlineData("-620", null)]
    [InlineData("2147483648", null)]
    [InlineData("620 621", null)]
    [InlineData("appid=620", null)]
    [InlineData("", null)]
    [InlineData("000000000000000000000000000000620", null)]
    public void The_number_of_the_file_next_to_the_program(string text, int? expected)
    {
        var program = Program("disk/games/Rocket/run.exe");
        Write("disk/games/Rocket/steam_appid.txt", text);

        Assert.Equal(expected, Number(program));
    }

    [Theory]
    [InlineData("disk/games/Rocket/a/b/c/run.exe", true)]
    [InlineData("disk/games/Rocket/a/b/c/d/run.exe", false)]
    public void The_file_is_looked_for_up_to_three_folders_above(string path, bool isFound)
    {
        Write("disk/games/Rocket/steam_appid.txt", "620");

        Assert.Equal(isFound ? 620 : null, Number(Program(path)));
    }

    [Fact]
    public void The_nearest_file_wins_also_when_it_is_broken()
    {
        var program = Program("disk/games/Rocket/bin/run.exe");
        Write("disk/games/Rocket/steam_appid.txt", "620");
        Write("disk/games/Rocket/bin/steam_appid.txt", "700");
        Assert.Equal(700, Number(program));

        Write("disk/games/Rocket/bin/steam_appid.txt", "broken");

        Assert.Null(Number(program));
        AssertLogged();
    }

    [Fact]
    public void The_file_is_not_looked_for_above_the_game_or_in_the_root_of_a_disk()
    {
        var program = Program("disk/games/Rocket/run.exe");
        Write("disk/games/steam_appid.txt", "620");

        Assert.Null(Number(program, gameFolder: At("disk/games/Rocket")));
        Assert.Equal(620, Number(program));
        Assert.Null(Number(program, disks: At("disk/games")));
    }

    [Fact]
    public void A_link_that_leaves_is_not_followed()
    {
        OnlyOnLinux("Making links on Windows needs a permission.");
        var program = Program("disk/games/Rocket/run.exe");
        var outside = Write("outside/steam_appid.txt", "620");
        File.CreateSymbolicLink(At("disk/games/Rocket/steam_appid.txt"), outside);

        Assert.Null(Number(program, gameFolder: At("disk/games/Rocket")));
    }

    /// <summary>The number that the reading of the hours takes from the file, seen in the time counted under it.</summary>
    private int? Number(string program, string? gameFolder = null, params string[] disks)
    {
        Shortcuts((Signed, "Mine", program));
        Write(Config + "localconfig.vdf", SteamFiles.AppTimes((480, 5), (620, 5), (700, 5), (int.MaxValue, 5)));
        var game = new LocalGame(
            Guid.NewGuid(), "Rocket", GameStore.Steam, gameFolder ?? program, null, null, false, LocalGameStatus.InLibrary)
        {
            IsProgram = gameFolder is null,
            GameId = 3,
            Shortcut = new SteamShortcut(Id, program),
        };
        SearchPlace[] places = [Home, .. disks.Select(disk => new SearchPlace(disk, PlaceKind.Disk))];

        var times = new SteamShortcutHours(new FixedPlaces(places), () => [], Log).Read([game], Token);

        return times.Count == 0 ? null : times[0].SteamAppId;
    }

    private static FoundGame Shortcut(string title, string program, int? minutes = null)
        => new(title, GameStore.Steam, program, null, minutes, true, true) { Shortcut = new SteamShortcut(Id, program) };

    private IReadOnlyList<FoundGame> Merge(IReadOnlyList<FoundGame> games)
        => new GameFinder([new FixedSource(games)], Log).FindAsync([Home], null, Token).GetAwaiter().GetResult().Games;

    private sealed class FixedSource(IReadOnlyList<FoundGame> games) : IGameSource
    {
        public IEnumerable<FoundGame> Find(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken) => games;
    }

    private sealed class FixedPlaces(IReadOnlyList<SearchPlace> places) : IPlaces
    {
        public IReadOnlyList<SearchPlace> Current() => places;
    }
}
