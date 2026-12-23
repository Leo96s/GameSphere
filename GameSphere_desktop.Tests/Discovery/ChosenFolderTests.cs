using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Tests.Discovery;

public sealed class ChosenFolderTests : DiscoveryTest
{
    [Fact]
    public async Task Each_folder_with_a_program_up_to_three_levels_is_a_game_to_confirm()
    {
        Program("chosen/Zero/game.exe");
        Program("chosen/Three/a/b/c/game.exe");
        Program("chosen/Four/a/b/c/d/game.exe");
        Write("chosen/Photos/cat.png", "x");
        Program("chosen/setup.exe");

        var games = await Find("chosen");

        Assert.Equal(["Three", "Zero"], Titles(games));
        Assert.All(games, game => Assert.Equal((GameStore.Folder, true), (game.Store, game.NeedsConfirmation)));
    }

    [Fact]
    public async Task The_folder_itself_is_the_game_when_only_it_has_a_program()
    {
        Program("My game/game.exe");
        Write("My game/data/file.bin", "x");

        var game = Assert.Single(await Find("My game"));

        Assert.Equal(new FoundGame("My game", GameStore.Folder, At("My game"), null, null, true), game);
    }

    [Fact]
    public async Task A_folder_without_programs_has_no_games()
    {
        Write("chosen/Photos/cat.png", "x");

        Assert.Empty(await Find("chosen"));
    }

    [Fact]
    public void Only_a_chosen_folder_is_searched_for_programs()
    {
        Program("disk/Something/game.exe");
        Program("home/Something/game.exe");

        Assert.Empty(Search(new FolderSource(Log), Disk, Home));
    }

    [Theory]
    [InlineData("lib")]
    [InlineData("lib/steamapps")]
    [InlineData("lib/steamapps/common")]
    public async Task A_steam_library_is_read_as_one(string chosen)
    {
        Program("lib/steamapps/common/Folder/game.exe");
        Write("lib/steamapps/appmanifest_10.acf", SteamFiles.Manifest(10, "Real title", "Folder"));

        var game = Assert.Single(await Find(chosen));

        Assert.Equal(("Real title", GameStore.Steam, 10, false), (game.Title, game.Store, game.SteamAppId!.Value, game.NeedsConfirmation));
    }

    [Theory]
    [InlineData("GOG Games", "x/goggame-1.info", """{"gameId":"1","rootGameId":"1","name":"Real title"}""", GameStore.Gog)]
    [InlineData("XboxGames", "x/Content/MicrosoftGame.Config", """<Game><ShellVisuals DefaultDisplayName="Real title" /></Game>""", GameStore.Xbox)]
    [InlineData("EA Games", "x/__Installer/installerdata.xml", "<a><gameTitle>Real title</gameTitle></a>", GameStore.Ea)]
    [InlineData("Rockstar Games", "Real title/game.exe", "MZ", GameStore.Rockstar)]
    [InlineData("Ubisoft Game Launcher/games", "Real title/game.exe", "MZ", GameStore.Ubisoft)]
    public async Task A_library_of_a_store_is_read_as_one(string library, string file, string text, GameStore store)
    {
        Write($"{library}/{file}", text);

        var game = Assert.Single(await Find(library));

        Assert.Equal(("Real title", store, false), (game.Title, game.Store, game.NeedsConfirmation));
    }

    /// <summary>
    /// The plan makes every first level folder with a program a game, unless the chosen folder is a library itself.
    /// Whatever source answers for them, these games cannot vanish.
    /// </summary>
    [Theory]
    [InlineData("chosen", "EA Games/x/__Installer/installerdata.xml", "<a><gameTitle>Real title</gameTitle></a>", "EA Games/x/game.exe")]
    [InlineData("GOG Galaxy", "Games/x/goggame-1.info", """{"gameId":"1","rootGameId":"1","name":"Real title"}""", "Games/x/game.exe")]
    [InlineData("Ubisoft Game Launcher", "games/Real title/readme.txt", "text", "games/Real title/game.exe")]
    [InlineData("chosen", "Rockstar Games/Real title/readme.txt", "text", "Rockstar Games/Real title/game.exe")]
    [InlineData("chosen", "XboxGames/x/Content/MicrosoftGame.Config", "<Game />", "XboxGames/x/Content/game.exe")]
    public async Task Games_in_a_store_library_inside_the_chosen_folder_are_not_lost(string chosen, string file, string text, string program)
    {
        Write($"{chosen}/{file}", text);
        Program($"{chosen}/{program}");

        Assert.NotEmpty(await Find(chosen));
    }

    [Theory]
    [InlineData("GOG Galaxy")]
    [InlineData("chosen")]
    public async Task The_program_of_a_store_is_not_a_game(string chosen)
    {
        var store = chosen == "chosen" ? "chosen/GOG Galaxy" : chosen;
        Write(store + "/Games/x/goggame-1.info", """{"gameId":"1","rootGameId":"1","name":"Real title"}""");
        Program(store + "/GalaxyClient.exe");
        Program(store + "/Tools/tool.exe");

        Assert.Equal(["Real title"], Titles(await Find(chosen)));
    }

    private async Task<IReadOnlyList<FoundGame>> Find(string chosen)
        => (await Finder().FindAsync([new SearchPlace(At(chosen), PlaceKind.Folder)], null, Token)).Games;

    private GameFinder Finder()
    {
        var registry = new FakeRegistry();
        return new GameFinder(
            [
                new SteamSource(Log), new EpicSource(Log), new HeroicSource(Log), new GogSource(Log, registry), new XboxSource(Log), new EaSource(Log),
                new UbisoftSource(Log, registry), new RockstarSource(Log, registry), new RiotSource(Log), new FolderSource(Log),
            ], Log);
    }
}
