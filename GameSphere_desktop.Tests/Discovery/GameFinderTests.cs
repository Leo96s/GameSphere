using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Tests.Discovery;

public sealed class GameFinderTests : DiscoveryTest
{
    [Fact]
    public async Task The_same_path_counts_once()
    {
        var path = Folder("disk/Game");

        var game = Assert.Single(await Merge(Game("One name", path), Game("Another name", path + Path.DirectorySeparatorChar)));

        Assert.Equal("One name", game.Title);
    }

    [Fact]
    public async Task The_same_path_through_a_link_counts_once()
    {
        OnlyOnLinux("Links need special rights on Windows.");
        var path = Folder("disk/Game");
        Directory.CreateSymbolicLink(At("disk/Link"), path);

        Assert.Single(await Merge(Game("One name", path), Game("Another name", At("disk/Link"))));
    }

    [Fact]
    public async Task Games_opened_by_the_same_program_stay_apart()
    {
        var flatpak = Program("disk/flatpak");

        var games = await Merge(
            Game("One", flatpak, isProgram: true), Game("Two", flatpak, isProgram: true), Game("!!!", flatpak, isProgram: true),
            Game("???", flatpak, isProgram: true), Game("ONE", flatpak, isProgram: true), Game("!!!", flatpak, isProgram: true));

        Assert.Equal(["!!!", "???", "One", "Two"], Titles(games));
        Assert.All(games, game => Assert.True(game.IsProgram));
    }

    [Fact]
    public async Task The_same_steam_number_counts_once()
        => Assert.Single(await Merge(Game("One name", steam: 10), Game("Another name", steam: 10)));

    [Theory]
    [InlineData("Pokémon Legends", "POKEMON  legends")]
    [InlineData("Pokémon", "Poke\u0301mon")]
    [InlineData("The Witcher® 3: Wild Hunt™", "the witcher 3 - wild hunt")]
    [InlineData("Ação© Total!", "acao total")]
    public async Task The_same_simple_title_counts_once(string first, string second)
        => Assert.Single(await Merge(Game(first), Game(second)));

    [Theory]
    [InlineData("Portal", "Portal 2")]
    [InlineData("原神", "崩坏")]
    [InlineData("!!!", "???")]
    public async Task Different_titles_stay_apart(string first, string second)
        => Assert.Equal(2, (await Merge(Game(first), Game(second))).Count);

    [Fact]
    public async Task The_one_with_a_steam_number_stays_with_the_largest_time()
    {
        var game = Assert.Single(await Merge(
            Game("Game", minutes: 300, confirm: true), Game("GAME", steam: 10, minutes: 20), Game("game", minutes: null, confirm: true)));

        Assert.Equal(("GAME", 10, 300, false), (game.Title, game.SteamAppId!.Value, game.Minutes!.Value, game.NeedsConfirmation));
    }

    [Fact]
    public async Task Without_a_steam_number_the_first_stays()
    {
        var game = Assert.Single(await Merge(Game("Game"), Game("GAME", minutes: 5)));

        Assert.Equal(("Game", 5), (game.Title, game.Minutes!.Value));
    }

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    public async Task Confirmation_is_asked_only_when_all_ask(bool first, bool second, bool expected)
        => Assert.Equal(expected, Assert.Single(await Merge(Game("Game", confirm: first), Game("Game", confirm: second))).NeedsConfirmation);

    [Fact]
    public async Task One_game_can_join_two_others()
    {
        var path = Folder("disk/Game");

        var game = Assert.Single(await Merge(Game("First", steam: 10, minutes: 1), Game("Second", path, minutes: 9), Game("Third", path, steam: 10)));

        Assert.Equal(("First", 9), (game.Title, game.Minutes!.Value));
    }

    [Fact]
    public async Task Unknown_time_stays_unknown()
        => Assert.Null(Assert.Single(await Merge(Game("Game"), Game("Game"))).Minutes);

    [Theory]
    [InlineData("  Game \t\r\n", "Game")]
    [InlineData("Ga\u0000me\u0007\u001b[31m\u0085", "Game[31m")]
    [InlineData("\u202eemaG\u202c \u2066x\u2069\u200f", "emaG x")]
    [InlineData("Jogo 🎮", "Jogo 🎮")]
    [InlineData("<b>Game</b>", "<b>Game</b>")]
    public async Task Titles_are_cleaned(string title, string expected)
        => Assert.Equal(expected, Assert.Single(await Merge(Game(title))).Title);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\u0000\u0001\n")]
    [InlineData("\u202e\u200e")]
    public async Task Games_without_a_title_are_skipped(string title)
        => Assert.Equal(["Good"], Titles(await Merge(Game(title), Game("Good"))));

    [Fact]
    public async Task Broken_characters_do_not_stop_the_search()
    {
        // Built here because half characters do not survive in test names.
        foreach (var title in new[] { "Half \ud83d", "\udfaeHalf", "Half \udfae\ud83d" })
        {
            Assert.Equal(["Good", "Half"], Titles(await Merge(Game(title), Game("Good"))));
        }
    }

    [Fact]
    public async Task Characters_that_unicode_reserves_do_not_stop_the_search()
    {
        foreach (var reserved in new[] { '\ufffe', '\uffff', '\ufdd0' })
        {
            Assert.Contains("Good", Titles(await Merge(Game("Odd" + reserved), Game("Good"))));
        }
    }

    [Fact]
    public async Task Titles_have_up_to_200_characters_and_never_half_of_one()
    {
        Assert.Equal(200, Assert.Single(await Merge(Game(new string('a', 200)))).Title.Length);
        Assert.Equal(200, Assert.Single(await Merge(Game(new string('a', 5000)))).Title.Length);
        Assert.Equal(new string('a', 199), Assert.Single(await Merge(Game(new string('a', 199) + "🎮"))).Title);
        Assert.Equal(new string('a', 199), Assert.Single(await Merge(Game(new string('a', 199) + " b"))).Title);
    }

    [Fact]
    public async Task Stops_at_2000_games()
    {
        var one = new FakeSource(Endless("a"));
        var two = new FakeSource(Endless("b"));

        Assert.Equal(2000, (await Finder(one, two).FindAsync([Home, Disk], null, Token)).Games.Count);
    }

    [Fact]
    public async Task A_source_that_fails_is_logged_and_the_others_go_on()
    {
        var broken = new FakeSource(Failing());

        var result = await Finder(broken, new FakeSource([Game("Good")]), new FakeSource(Failing(cancel: true))).FindAsync([Disk], null, Token);

        Assert.Contains("Good", Titles(result.Games));
        Assert.Equal(2, Log.Entries.Count);
        Assert.IsType<InvalidOperationException>(Log.Entries[0].Error);
    }

    [Fact]
    public async Task What_was_left_out_is_joined_from_every_source_and_place()
    {
        var finder = Finder(new FakeSource([], "Proton", "Tool"), new FakeSource([], "tool", "Another"));

        Assert.Equal(["Another", "Proton", "Tool"], (await finder.FindAsync([Home, Disk], null, Token)).LeftOut);
    }

    [Fact]
    public async Task Progress_tells_when_each_place_starts_and_ends()
    {
        var progress = new ListProgress();
        var gone = new SearchPlace(At("gone"), PlaceKind.Disk);
        Write("disk/XboxGames/Game/Content/MicrosoftGame.Config", "<Game />");

        await Finder(new XboxSource(Log)).FindAsync([Home, Disk, gone], progress, Token);

        Assert.Equal([(Home, false), (Home, true), (Disk, false), (Disk, true), (gone, false), (gone, true)],
            progress.Reports.Select(report => (report.Place, report.Done)));
        Assert.Equal([0, 0, 0, 1, 0, 0], progress.Reports.Select(report => report.Games.Count));
    }

    [Fact]
    public async Task Progress_has_every_game_so_far_once()
    {
        var progress = new ListProgress();
        Write("home/XboxGames/Shared/Content/MicrosoftGame.Config", "<Game />");
        Write("disk/XboxGames/Shared/Content/MicrosoftGame.Config", "<Game />");
        Write("disk/XboxGames/Other/Content/MicrosoftGame.Config", "<Game />");

        await Finder(new XboxSource(Log)).FindAsync([Home, Disk], progress, Token);

        Assert.Equal(["", "Shared", "Shared", "Other|Shared"], progress.Reports.Select(report => string.Join('|', Titles(report.All))));
    }

    [Fact]
    public async Task A_cancelled_search_does_not_start()
    {
        var source = new FakeSource([Game("Game")]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Finder(source).FindAsync([Disk], null, new CancellationToken(true)));

        Assert.Equal(0, source.Searches);
    }

    [Fact]
    public async Task Cancelling_in_the_middle_stops_and_the_finder_can_be_used_again()
    {
        using var cancel = new CancellationTokenSource();
        var progress = new ListProgress(report =>
        {
            if (report.Done)
            {
                cancel.Cancel();
            }
        });
        Write("disk/XboxGames/Game/Content/MicrosoftGame.Config", "<Game />");
        var finder = Finder(new XboxSource(Log));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => finder.FindAsync([Home, Disk], progress, cancel.Token));

        Assert.DoesNotContain(progress.Reports, report => report.Place == Disk && report.Done);
        Assert.Empty(Log.Entries);
        Assert.Single((await finder.FindAsync([Disk], null, Token)).Games);
    }

    [Fact]
    public void Every_source_obeys_a_cancelled_search()
    {
        var registry = new FakeRegistry();
        IGameSource[] sources =
        [
            new SteamSource(Log), new EpicSource(Log), new HeroicSource(Log), new GogSource(Log, registry), new XboxSource(Log), new EaSource(Log),
            new UbisoftSource(Log, registry), new RockstarSource(Log, registry), new RiotSource(Log), new FolderSource(Log),
        ];

        Assert.All(sources, source => Assert.ThrowsAny<OperationCanceledException>(() => source.Find([Disk], new CancellationToken(true)).ToList()));
        Assert.Empty(Log.Entries);
    }

    [Fact]
    public async Task A_search_changes_nothing_in_the_disks()
    {
        BuildEveryStore();
        var before = Tree();

        var result = await EveryStore().FindAsync([Home, Disk, new SearchPlace(At("chosen"), PlaceKind.Folder)], null, Token);

        Assert.Equal(
            ["Chosen", "Ea", "Epic", "Gog", "Heroic", "Rockstar", "Steam", "Ubisoft", "VALORANT", "Xbox"], Titles(result.Games));
        Assert.Equal(["Proton 9"], result.LeftOut);
        Assert.Equal(before, Tree());
        Assert.NotEmpty(Log.Entries);
    }

    private void BuildEveryStore()
    {
        const string steam = "home/.local/share/Steam/";
        Folder(steam + "steamapps/common/Steam");
        Write(steam + "steamapps/appmanifest_10.acf", SteamFiles.Manifest(10, "Steam", "Steam"));
        Write(steam + "steamapps/appmanifest_11.acf", SteamFiles.Manifest(11, "Proton 9", "Steam"));
        Write(steam + "steamapps/appmanifest_12.acf", "broken {");
        Write(steam + "userdata/1/config/localconfig.vdf", SteamFiles.LocalConfig((10, "5")));
        Write(steam + "userdata/1/config/shortcuts.vdf", SteamFiles.Shortcuts());
        Write(steam + "appcache/appinfo.vdf", SteamFiles.AppInfo(29, (10, "game"), (11, "tool")));
        Json("disk/ProgramData/Epic/EpicGamesLauncher/Data/Manifests/a.item", new
        {
            DisplayName = "Epic", AppName = "A", InstallLocation = Folder("disk/Epic Games/Epic"), AppCategories = new[] { "games" },
        });
        Json("home/.config/heroic/legendaryConfig/legendary/installed.json", new
        {
            h = new { title = "Heroic", install_path = Folder("home/Games/Heroic") },
        });
        Write("disk/GOG Games/Gog/goggame-1.info", """{"gameId":"1","rootGameId":"1","name":"Gog"}""");
        Write("disk/XboxGames/Xbox/Content/MicrosoftGame.Config", "<Game />");
        Write("disk/Program Files/EA Games/Ea/__Installer/installerdata.xml", "<a />");
        Program("disk/Ubisoft Game Launcher/games/Ubisoft/game.exe");
        Program("disk/Rockstar Games/Rockstar/game.exe");
        Write("disk/ProgramData/Riot Games/Metadata/valorant.live/valorant.live.product_settings.yaml",
            "product_install_full_path: " + Folder("disk/Riot Games/VALORANT"));
        Program("chosen/Chosen/game.exe");
    }

    private GameFinder EveryStore()
    {
        var registry = new FakeRegistry();
        return Finder(
            new SteamSource(Log), new EpicSource(Log), new HeroicSource(Log), new GogSource(Log, registry), new XboxSource(Log), new EaSource(Log),
            new UbisoftSource(Log, registry), new RockstarSource(Log, registry), new RiotSource(Log), new FolderSource(Log));
    }

    // The time is asked for each entry: the one Windows gives while listing a folder may be late.
    private List<string> Tree()
        => [.. new DirectoryInfo(Root).EnumerateFileSystemInfos("*", SearchOption.AllDirectories)
            .Select(entry => $"{entry.FullName}|{File.GetLastWriteTimeUtc(entry.FullName).Ticks}|{entry.Attributes}|"
                + (entry is FileInfo ? Convert.ToHexString(File.ReadAllBytes(entry.FullName)) : ""))
            .Order(StringComparer.Ordinal)];

    private GameFinder Finder(params IGameSource[] sources) => new(sources, Log);

    private async Task<IReadOnlyList<FoundGame>> Merge(params FoundGame[] games)
        => (await Finder([.. games.Select(game => new FakeSource([game]))]).FindAsync([Disk], null, Token)).Games;

    private int _games;

    private FoundGame Game(string title, string? path = null, int? steam = null, int? minutes = null, bool confirm = false, bool isProgram = false)
        => new(title, GameStore.Folder, path ?? At("disk/unique-" + _games++), steam, minutes, confirm, isProgram);

    private IEnumerable<FoundGame> Endless(string prefix)
    {
        for (var i = 0; ; i++)
        {
            yield return Game(prefix + i);
        }
    }

    private IEnumerable<FoundGame> Failing(bool cancel = false)
    {
        yield return Game("Before");
        throw cancel ? new OperationCanceledException() : new InvalidOperationException("broken");
    }

    private sealed class FakeSource(IEnumerable<FoundGame> games, params string[] leftOut) : IGameSource
    {
        public int Searches { get; private set; }

        public IReadOnlyList<string> LeftOut => leftOut;

        public IEnumerable<FoundGame> Find(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken)
        {
            Searches++;
            return games;
        }
    }

    /// <summary>Unlike Progress, it reports at once and in order.</summary>
    private sealed class ListProgress(Action<SearchProgress>? then = null) : IProgress<SearchProgress>
    {
        public List<SearchProgress> Reports { get; } = [];

        public void Report(SearchProgress value)
        {
            Reports.Add(value);
            then?.Invoke(value);
        }
    }
}
