using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Tests.Discovery;

/// <summary>The stores that are found by the folders they install games in.</summary>
public sealed class StoreFolderTests : DiscoveryTest
{
    private const string GogInfo = """{"gameId":"1","rootGameId":"1","name":"Real title"}""";
    private const string XboxConfig = """<Game><ShellVisuals DefaultDisplayName="Real title" /></Game>""";
    private const string EaData = """<DiPManifest><gameTitles><gameTitle locale="de_DE">Falsch</gameTitle><gameTitle locale="en_US">Real title</gameTitle></gameTitles></DiPManifest>""";

    [Theory]
    [InlineData(GameStore.Gog, "GOG Games/x/goggame-1.info", GogInfo)]
    [InlineData(GameStore.Gog, "Program Files (x86)/GOG Galaxy/Games/x/goggame-1.info", GogInfo)]
    [InlineData(GameStore.Xbox, "XboxGames/x/Content/MicrosoftGame.Config", XboxConfig)]
    [InlineData(GameStore.Xbox, "XboxGames/x/Content/MICROSOFTGAME.CONFIG", XboxConfig)]
    [InlineData(GameStore.Ea, "Program Files/EA Games/x/__Installer/installerdata.xml", EaData)]
    public void Finds_a_game_with_its_title(GameStore store, string file, string text)
    {
        Write("disk/" + file, text);

        var game = Assert.Single(Search(Source(store), Disk));

        var folder = At("disk/" + file[..(file.IndexOf("/x/", StringComparison.Ordinal) + 2)]);
        Assert.Equal(new FoundGame("Real title", store, folder, null, null, false), game);
    }

    [Theory]
    [InlineData(GameStore.Gog, "GOG Games/{0}/goggame-1.info", GogInfo)]
    [InlineData(GameStore.Xbox, "XboxGames/{0}/Content/MicrosoftGame.Config", XboxConfig)]
    [InlineData(GameStore.Ea, "Program Files/EA Games/{0}/__Installer/installerdata.xml", EaData)]
    public void Broken_cut_and_large_files_are_logged_and_do_not_stop_the_others(GameStore store, string file, string text)
    {
        Write("disk/" + string.Format(file, "a-empty"), "");
        Write("disk/" + string.Format(file, "b-cut"), text[..^4]);
        Write("disk/" + string.Format(file, "c-large"), text + new string(' ', MaxFileBytes));
        Write("disk/" + string.Format(file, "d-binary"), [0, 1, 2, 255, 254]);
        Folder("disk/" + string.Format(file, "e-folder"));
        Write("disk/" + string.Format(file, "f-good"), text);

        var game = Assert.Single(Search(Source(store), Disk));

        Assert.Equal("f-good", Path.GetFileName(game.Path));
        Assert.Equal(4, Log.Entries.Count);
    }

    [Theory]
    [InlineData("""{"gameId":"2","rootGameId":"1","name":"Extra"}""")]
    [InlineData("""{"gameId":"2","name":"No root"}""")]
    [InlineData("""{"name":"No number"}""")]
    [InlineData("""{"gameId":"","rootGameId":"","name":"Empty"}""")]
    [InlineData("[]")]
    public void Gog_only_counts_main_games(string extra)
    {
        Write("disk/GOG Games/x/goggame-1.info", GogInfo);
        Write("disk/GOG Games/x/goggame-2.info", extra);
        Write("disk/GOG Games/x/other.info", """{"gameId":"3","rootGameId":"3","name":"Not from GOG"}""");
        Write("disk/GOG Games/deep/er/goggame-4.info", """{"gameId":"4","rootGameId":"4","name":"Too deep"}""");

        Assert.Equal(["Real title"], Titles(Search(Source(GameStore.Gog), Disk)));
    }

    [Theory]
    [InlineData("""<Game><ShellVisuals DefaultDisplayName="ms-resource:Title" /></Game>""")]
    [InlineData("""<Game><ShellVisuals DefaultDisplayName="MS-RESOURCE:Title" /></Game>""")]
    [InlineData("""<Game><ShellVisuals DefaultDisplayName="  " /></Game>""")]
    [InlineData("<Game><ShellVisuals /></Game>")]
    [InlineData("<Game />")]
    public void Xbox_uses_the_folder_when_there_is_no_title(string config)
    {
        Write("disk/XboxGames/Folder title/Content/MicrosoftGame.Config", config);

        Assert.Equal(["Folder title"], Titles(Search(Source(GameStore.Xbox), Disk)));
    }

    [Fact]
    public void Xbox_leaves_out_saves_and_folders_without_the_file()
    {
        Write("disk/XboxGames/GameSave/Content/MicrosoftGame.Config", XboxConfig);
        Program("disk/XboxGames/No file/Content/game.exe");

        Assert.Empty(Search(Source(GameStore.Xbox), Disk));
    }

    [Theory]
    [InlineData("<DiPManifest />", "Folder title")]
    [InlineData("<DiPManifest><gameTitle> </gameTitle></DiPManifest>", "Folder title")]
    [InlineData("""<game><metadata><localeInfo locale="en_US"><title>Old form</title></localeInfo></metadata></game>""", "Old form")]
    public void Ea_uses_the_title_of_the_file_or_the_folder(string data, string title)
    {
        Write("disk/Program Files/EA Games/Folder title/__Installer/installerdata.xml", data);
        Program("disk/Program Files/EA Games/No file/game.exe");

        Assert.Equal([title], Titles(Search(Source(GameStore.Ea), Disk)));
    }

    [Theory]
    [InlineData(GameStore.Xbox, "disk/XboxGames/x/Content/MicrosoftGame.Config", """<Game><ShellVisuals DefaultDisplayName="&t;" /></Game>""")]
    [InlineData(GameStore.Ea, "disk/Program Files/EA Games/x/__Installer/installerdata.xml", "<a><gameTitle>&t;</gameTitle></a>")]
    public void Xml_with_a_document_type_is_refused(GameStore store, string file, string body)
    {
        var secret = Write("secret.txt", "secret contents");
        string[] types =
        [
            "<!DOCTYPE a>",
            "<!DOCTYPE a [<!ENTITY t \"inside\">]>",
            $"<!DOCTYPE a [<!ENTITY t SYSTEM \"{new Uri(secret).AbsoluteUri}\">]>",
            "<!DOCTYPE a [<!ENTITY u \"uuuuuuuuuu\"><!ENTITY t \"&u;&u;&u;&u;&u;\">]>",
        ];
        for (var i = 0; i < types.Length; i++)
        {
            Write(file, types[i] + body);
            Assert.Empty(Search(Source(store), Disk));
            Assert.Equal(i + 1, Log.Entries.Count);
        }
    }

    [Theory]
    [InlineData(60, 1)]
    [InlineData(70, 0)]
    [InlineData(50_000, 0)]
    public void Xml_is_read_up_to_64_levels(int levels, int games)
    {
        var nested = string.Concat(Enumerable.Repeat("<a>", levels)) + string.Concat(Enumerable.Repeat("</a>", levels));
        Write("disk/XboxGames/x/Content/MicrosoftGame.Config", "<Game>" + nested + "</Game>");

        Assert.Equal(games, Search(Source(GameStore.Xbox), Disk).Count);
    }

    [Theory]
    [InlineData(GameStore.Ubisoft, "Program Files (x86)/Ubisoft/Ubisoft Game Launcher/games")]
    [InlineData(GameStore.Ubisoft, "Program Files (x86)/Ubisoft Game Launcher/games")]
    [InlineData(GameStore.Ubisoft, "Ubisoft Game Launcher/games")]
    [InlineData(GameStore.Rockstar, "Program Files/Rockstar Games")]
    [InlineData(GameStore.Rockstar, "Rockstar Games")]
    public void Ubisoft_and_rockstar_need_a_program_up_to_two_levels(GameStore store, string library)
    {
        Program($"disk/{library}/Zero/game.exe");
        Program($"disk/{library}/One/bin/game.EXE");
        Program($"disk/{library}/Two/bin/x64/game.exe");
        Program($"disk/{library}/Three/a/b/c/game.exe");
        Write($"disk/{library}/None/readme.txt", "text");

        var games = Search(Source(store), Disk);

        Assert.Equal(["One", "Two", "Zero"], Titles(games));
        Assert.All(games, game => Assert.Equal((store, false), (game.Store, game.NeedsConfirmation)));
    }

    [Fact]
    public void Rockstar_leaves_out_its_own_programs()
    {
        Program("disk/Rockstar Games/Launcher/Launcher.exe");
        Program("disk/Rockstar Games/social club/socialclub.exe");
        Program("disk/Rockstar Games/Game/game.exe");

        Assert.Equal(["Game"], Titles(Search(Source(GameStore.Rockstar), Disk)));
    }

    [Theory]
    [InlineData(GameStore.Gog)]
    [InlineData(GameStore.Ubisoft)]
    [InlineData(GameStore.Rockstar)]
    public void The_registry_is_read_with_the_system_disk_only(GameStore store)
    {
        var system = Place("system", PlaceKind.System);
        var registry = new FakeRegistry(
            new RegisteredGame("Titled", Folder("disk/a/Folder one")),
            new RegisteredGame(null, Folder("disk/a/Folder two")),
            new RegisteredGame("Gone", At("disk/a/gone")),
            new RegisteredGame("Empty", ""),
            new RegisteredGame("Relative", "a"),
            new RegisteredGame("Broken", "C:\\\0"));

        Assert.Equal(["Folder two", "Titled"], Titles(Search(Source(store, registry), system, Disk)));
        Assert.Empty(Search(Source(store, registry), Disk));
    }

    [Fact]
    public void Rockstar_programs_in_the_registry_do_not_count()
    {
        var registry = new FakeRegistry(
            new RegisteredGame("Launcher", Folder("disk/a/Launcher")), new RegisteredGame("Social Club", Folder("disk/a/Social Club")));

        Assert.Empty(Search(new RockstarSource(Log, registry), Place("system", PlaceKind.System)));
    }

    [Theory]
    [InlineData("league_of_legends.live", "League of Legends")]
    [InlineData("valorant.live", "VALORANT")]
    [InlineData("bacon.live", "Legends of Runeterra")]
    [InlineData("riot_client.live", null)]
    [InlineData("other.live", null)]
    public void Riot_only_knows_its_games(string product, string? title)
    {
        Riot(product, $"product_install_full_path: \"{Folder("disk/Riot Games/x").Replace(@"\", "/")}\"");

        Assert.Equal(title is null ? [] : [title], Titles(Search(Source(GameStore.Riot), Disk)));
    }

    [Fact]
    public void Riot_reads_every_way_of_writing_the_path()
    {
        var path = Folder("disk/Riot Games/It's here");
        foreach (var text in new[] { $"\"{path.Replace(@"\", @"\\")}\"", $"'{path.Replace("'", "''")}'", path })
        {
            Riot("valorant.live", $"locale: en\r\nproduct_install_full_path: {text}\r\nother: 1\r\n");
            Assert.Equal(path, Assert.Single(Search(Source(GameStore.Riot), Disk)).Path);
        }
    }

    [Theory]
    [InlineData("")]
    [InlineData("locale: en")]
    [InlineData("product_install_full_path:")]
    [InlineData("product_install_full_path: \"")]
    [InlineData("product_install_full_path: \"/not/there\"")]
    public void A_broken_riot_file_does_not_stop_the_others(string text)
    {
        Riot("bacon.live", text);
        Riot("valorant.live", "product_install_full_path: " + Folder("disk/Riot Games/x"));

        Assert.Equal(["VALORANT"], Titles(Search(Source(GameStore.Riot), Disk)));
    }

    [Fact]
    public void A_large_riot_file_is_refused()
    {
        Riot("valorant.live", "product_install_full_path: " + Folder("disk/x") + "\n" + new string('#', MaxFileBytes));

        Assert.Empty(Search(Source(GameStore.Riot), Disk));
        AssertLogged();
    }

    private void Riot(string product, string text)
        => Write($"disk/ProgramData/Riot Games/Metadata/{product}/{product}.product_settings.yaml", text);

    private GameSource Source(GameStore store, IStoreRegistry? registry = null) => store switch
    {
        GameStore.Gog => new GogSource(Log, registry ?? new FakeRegistry()),
        GameStore.Ubisoft => new UbisoftSource(Log, registry ?? new FakeRegistry()),
        GameStore.Rockstar => new RockstarSource(Log, registry ?? new FakeRegistry()),
        GameStore.Xbox => new XboxSource(Log),
        GameStore.Ea => new EaSource(Log),
        GameStore.Riot => new RiotSource(Log),
        _ => throw new ArgumentOutOfRangeException(nameof(store)),
    };
}
