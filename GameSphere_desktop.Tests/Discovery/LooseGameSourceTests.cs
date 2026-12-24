using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Tests.Discovery;

/// <summary>Games that no store knows, found by themselves in the disks and in the folder of the person.</summary>
public sealed class LooseGameSourceTests : DiscoveryTest
{
    [Fact]
    public void Folders_of_the_root_and_inside_them_with_a_program_up_to_three_levels_are_games_to_confirm()
    {
        Program("disk/Counter-Strike 1.6/hl.exe");
        Program("disk/Games/Split Fiction/Split/Binaries/Win64/Split.exe");
        Program("disk/Games/Deep/a/b/c/game.exe");
        Program("disk/Games/Too deep/a/b/c/d/game.exe");
        Write("disk/Photos/2026/cat.png", "x");
        Program("disk/loose.exe");

        var games = Find(Disk);

        Assert.Equal(["Counter-Strike 1.6", "Deep", "Split Fiction"], Titles(games));
        Assert.All(games, game => Assert.Equal((GameStore.Folder, true), (game.Store, game.NeedsConfirmation)));
    }

    [Theory]
    [InlineData("bin")]
    [InlineData("Binaries/Win64")]
    [InlineData("x64")]
    [InlineData("lib")]
    public void When_only_generic_folders_have_a_program_the_game_is_the_folder_above(string inside)
    {
        Program($"disk/My game/{inside}/game.exe");

        Assert.Equal(["My game"], Titles(Find(Disk)));
    }

    [Fact]
    public void A_folder_made_by_unreal_is_one_game()
    {
        Program("disk/Split Fiction/Split/Binaries/Win64/Split.exe");
        Program("disk/Split Fiction/Engine/Binaries/Win64/CrashReportClient.exe");

        Assert.Equal(["Split Fiction"], Titles(Find(Disk)));
    }

    [Fact]
    public void Installers_alone_are_not_a_game()
    {
        Program("disk/Downloads/setup_game.exe");
        Program("disk/Redist/vcredist_x64.exe");
        Program("disk/Old/unins000.exe");

        Assert.Empty(Find(Disk));
    }

    [Theory]
    [InlineData("Windows/System32")]
    [InlineData("Windows.old/x")]
    [InlineData("ProgramData/x")]
    [InlineData("$Recycle.Bin/x")]
    [InlineData(".Trash-1000/x")]
    [InlineData("Users/someone/Downloads/x")]
    [InlineData("usr/local")]
    [InlineData("SteamLibrary/common")]
    [InlineData("Epic Games/x")]
    [InlineData("XboxGames/x")]
    [InlineData("Games/.hidden")]
    [InlineData("Games/GOG Galaxy")]
    [InlineData("hp/HPQWare")]
    [InlineData("System.sav/Util")]
    [InlineData("SwSetup/Driver")]
    public void System_store_user_and_hidden_folders_stay_out(string folder)
    {
        Program($"disk/{folder}/game.exe");

        Assert.Empty(Find(Disk));
    }

    [Fact]
    public void A_steam_library_and_a_game_of_a_store_stay_out_whatever_their_name()
    {
        Program("disk/Jogos/steamapps/common/A/game.exe");
        Program("disk/Stuff/Gog one/game.exe");
        Write("disk/Stuff/Gog one/goggame-1.info", """{"gameId":"1","rootGameId":"1","name":"Real"}""");

        Assert.Empty(Find(Disk));
    }

    [Theory]
    [InlineData("UnityPlayer.dll")]
    [InlineData("steam_api64.dll")]
    [InlineData("libsteam_api.so")]
    [InlineData("Engine/Binaries/x")]
    [InlineData("Project/Content/Paks/game.pak")]
    [InlineData("game.pck")]
    [InlineData("Game_Data/Plugins/x86_64/steam_api64.dll")]
    public void In_program_files_and_the_personal_folder_only_folders_with_a_sign_of_an_engine_count(string sign)
    {
        foreach (var root in new[] { "disk/Program Files/Vendor", "disk/Program Files (x86)", "home/Documents", "home" })
        {
            var name = "Game " + root.Replace('/', ' ');
            Program($"{root}/{name}/game.exe");
            Write($"{root}/{name}/{sign}", "x");
            Program($"{root}/Plain {root.Replace('/', ' ')}/tool.exe");
        }

        var games = Find(Disk, Home);

        Assert.Equal(
            ["Game disk Program Files (x86)", "Game disk Program Files Vendor", "Game home", "Game home Documents"], Titles(games));
    }

    [Fact]
    public void A_folder_with_a_stray_program_in_the_personal_folder_does_not_hide_its_games()
    {
        Program("home/Downloads/something.exe");
        Program("home/Downloads/Hollow/game.exe");
        Write("home/Downloads/Hollow/UnityPlayer.dll", "x");

        Assert.Equal(["Hollow"], Titles(Find(Home)));
    }

    [Fact]
    public void The_programs_of_the_person_are_seen_on_a_windows_disk()
    {
        Program("disk/Users/rita/AppData/Local/Programs/Indie/game.exe");
        Write("disk/Users/rita/AppData/Local/Programs/Indie/UnityPlayer.dll", "x");
        Program("disk/Users/rita/AppData/Local/Programs/Editor/code.exe");
        Program("disk/Users/other/AppData/Local/Programs/Theirs/game.exe");
        Write("disk/Users/other/AppData/Local/Programs/Theirs/UnityPlayer.dll", "x");

        Assert.Equal(["Indie"], Titles(Search(new LooseGameSource(Log, At("disk/Users/rita")), Disk)));
        // Whose disk it is, nobody knows: nothing of its users is read.
        Assert.Empty(Find(Disk));
    }

    [Fact]
    public void A_program_beside_the_folders_of_games_keeps_them_and_itself()
    {
        Program("disk/Games/tool.exe");
        Program("disk/Games/Portal/portal.exe");

        Assert.Equal(["Games", "Portal"], Titles(Find(Disk)));
    }

    [Fact]
    public void A_folder_with_a_sign_of_its_own_is_the_only_game_of_it()
    {
        Program("disk/Hollow/hollow.exe");
        Write("disk/Hollow/UnityPlayer.dll", "x");
        Program("disk/Hollow/Editor/editor.exe");

        Assert.Equal(["Hollow"], Titles(Find(Disk)));
    }

    [Fact]
    public void A_huge_folder_of_the_root_does_not_take_the_turn_of_the_others()
    {
        for (var i = 0; i < 60; i++)
        {
            Folder($"disk/A huge one/data {i}/below");
        }

        Program("disk/B game/game.exe");
        Program("disk/C game/game.exe");

        var games = Search(new LooseGameSource(Log, maxFolders: 1000, maxFoldersPerRoot: 20), Disk);

        Assert.Equal(["B game", "C game"], Titles(games));
        var entry = Assert.Single(Log.Entries);
        Assert.DoesNotContain("huge", entry.Error.Message);
        Assert.DoesNotContain(At("disk"), entry.Error.Message);
    }

    [Fact]
    public void The_personal_folder_inside_a_disk_is_searched_for_games_with_a_sign()
    {
        Program("disk/Users/rita/Desktop/Hollow/game.exe");
        Write("disk/Users/rita/Desktop/Hollow/UnityPlayer.dll", "x");
        Program("disk/Users/other/Desktop/Theirs/game.exe");
        Write("disk/Users/other/Desktop/Theirs/UnityPlayer.dll", "x");

        var games = Search(new LooseGameSource(Log, At("disk/Users/rita")), Disk);

        Assert.Equal(["Hollow"], Titles(games));
    }

    [Fact]
    public void A_folder_the_person_chose_is_left_to_its_own_source()
    {
        Program("chosen/Game/game.exe");

        Assert.Empty(Find(new SearchPlace(At("chosen"), PlaceKind.Folder)));
    }

    [Fact]
    public void Links_that_leave_the_disk_are_ignored()
    {
        OnlyOnLinux("Links need special rights on Windows.");
        Program("outside/Away/game.exe");
        Program("disk/Here/game.exe");
        Directory.CreateSymbolicLink(At("disk/Link"), At("outside/Away"));

        Assert.Equal(["Here"], Titles(Find(Disk)));
    }

    /// <summary>Windows gives Program Files another name in some languages, and that name would escape its rules.</summary>
    [Fact]
    public void A_link_to_another_folder_of_the_disk_is_not_looked_at_twice()
    {
        OnlyOnLinux("Links need special rights on Windows.");
        Program("disk/Program Files/Tool/tool.exe");
        Program("disk/Games/Real/game.exe");
        Directory.CreateSymbolicLink(At("disk/Programas"), At("disk/Program Files"));
        Directory.CreateSymbolicLink(At("disk/Games/Shortcut"), At("disk/Program Files/Tool"));

        Assert.Equal(["Real"], Titles(Find(Disk)));
    }

    /// <summary>Some old games bring the folders of a Steam library with nothing in them.</summary>
    [Fact]
    public void A_game_with_an_empty_steam_folder_is_still_a_game()
    {
        Program("disk/Games/Old shooter/hl.exe");
        Write("disk/Games/Old shooter/steamapps/libraryfolders.vdf", "x");
        Program("disk/Games/Library/launcher.exe");
        Write("disk/Games/Library/steamapps/appmanifest_1.acf", "x");
        Program("disk/Games/Other library/launcher.exe");
        Program("disk/Games/Other library/steamapps/common/A/game.exe");

        Assert.Equal(["Old shooter"], Titles(Find(Disk)));
        Assert.Equal(["Old shooter"], Titles(new FolderSource(Log).Find([new SearchPlace(At("disk/Games"), PlaceKind.Folder)], Token)));
    }

    [Fact]
    public void A_folder_that_cannot_be_read_does_not_stop_the_search()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Modes need Linux.");
            return;
        }

        Assert.SkipUnless(Environment.UserName != "root", "Root reads everything.");
        Program("disk/Closed/game.exe");
        Program("disk/Open/game.exe");
        File.SetUnixFileMode(At("disk/Closed"), UnixFileMode.None);
        try
        {
            Assert.Equal(["Open"], Titles(Find(Disk)));
            AssertLogged();
        }
        finally
        {
            File.SetUnixFileMode(At("disk/Closed"), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void The_folders_looked_at_are_limited()
    {
        for (var i = 0; i < 20; i++)
        {
            Program($"disk/Game {i:00}/game.exe");
        }

        var games = Search(new LooseGameSource(Log, maxFolders: 10), Disk);

        Assert.InRange(games.Count, 1, 10);
    }

    [Fact]
    public void One_huge_folder_does_not_use_up_the_search()
    {
        for (var i = 0; i < LooseGameSource.MaxFoldersPerCandidate; i++)
        {
            Folder($"disk/A huge one/data/{i}");
        }

        Program("disk/B game/game.exe");

        Assert.Equal(["B game"], Titles(Search(new LooseGameSource(Log, maxFolders: 2 * LooseGameSource.MaxFoldersPerCandidate), Disk)));
    }

    [Fact]
    public async Task A_game_that_a_store_gives_is_never_repeated()
    {
        Program("disk/Games/Fortnite/FortniteGame/Binaries/Win64/game.exe");
        Program("disk/Other/Inner/game.exe");
        Program("disk/Mine/game.exe");
        var store = new FakeSource(
        [
            new FoundGame("Fortnite", GameStore.Epic, At("disk/Games/Fortnite/FortniteGame"), null, null, false),
            new FoundGame("Another name", GameStore.Heroic, At("disk/Other"), null, null, false),
        ]);

        var result = await new GameFinder([new LooseGameSource(Log), store], Log).FindAsync([Disk], null, Token);

        Assert.Equal(["Another name", "Fortnite", "Mine"], Titles(result.Games));
    }

    [Fact]
    public async Task The_store_wins_over_a_folder_with_the_same_title_found_first()
    {
        Program("disk/Hades/game.exe");
        var store = new FakeSource([new FoundGame("Hades", GameStore.Epic, At("home/Hades"), null, null, false)]);

        var result = await new GameFinder([new LooseGameSource(Log), store], Log).FindAsync([Disk], null, Token);

        Assert.Equal(GameStore.Epic, Assert.Single(result.Games).Store);
    }

    private List<FoundGame> Find(params SearchPlace[] places) => Search(new LooseGameSource(Log), places);

    private sealed class FakeSource(IReadOnlyList<FoundGame> games) : IGameSource
    {
        public IEnumerable<FoundGame> Find(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken) => games;
    }
}
