using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;

namespace GameSphere_desktop.Tests.Saves;

/// <summary>Criteria 11 to 13 of the plan of the Epic hours: the saves of the games of Heroic.</summary>
public sealed class HeroicSaveFolderTests : DiscoveryTest
{
    private const string Heroic = "home/.config/heroic/";
    private const string Own = "home/Games/Prefixes/Farol";

    [Theory]
    [InlineData("drive_c")]
    [InlineData("pfx/drive_c")]
    public void The_folder_of_the_person_in_a_prefix_of_one_game_is_only_of_that_game(string drive)
    {
        var user = Folder($"{Own}/{drive}/users/steamuser");
        Folder($"{Own}/{drive}/users/Public");
        Configure("Sugar", At(Own));

        Assert.Equal([new SaveFolder(user, true)], Of("Sugar"));
    }

    [Theory]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("""{"defaultSettings":{"winePrefix":""}}""")]
    public void A_general_configuration_that_does_not_say_the_default_prefix_leaves_every_prefix_in_doubt(string config)
    {
        Folder($"{Own}/drive_c/users/person");
        Configure("Sugar", At(Own));
        Json("home/.config/heroic/config.json", new { });
        File.WriteAllText(At("home/.config/heroic/config.json"), config);

        Assert.DoesNotContain(Of("Sugar"), folder => folder.IsExclusive);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Prefixes_that_reach_the_same_windows_disk_are_shared(bool isDefault)
    {
        Folder($"{Own}/pfx/drive_c/users/steamuser");
        Configure("Sugar", At(Own));
        if (isDefault)
        {
            Json("home/.config/heroic/config.json", new { defaultSettings = new { winePrefix = At($"{Own}/pfx") } });
        }
        else
        {
            Configure("Other", At($"{Own}/pfx"));
        }

        Assert.DoesNotContain(Of("Sugar"), folder => folder.IsExclusive);
    }

    [Fact]
    public void The_prefix_can_come_from_the_general_configuration_and_then_it_is_shared()
    {
        Folder($"{Own}/drive_c/users/person/Documents/Farol de Inverno");
        Folder($"{Own}/drive_c/users/person/Documents/Another Game");
        Folder($"{Own}/drive_c/users/person/AppData/Local/Studio/Farol de Inverno");
        Folder($"{Own}/drive_c/users/person/AppData/LocalLow/Farol de Inverno");
        Json(Heroic + "config.json", new { defaultSettings = new { winePrefix = At(Own) } });

        var found = Of("Sugar");

        Assert.All(found, folder => Assert.False(folder.IsExclusive));
        Assert.Equal(
            new[] { "AppData/Local/Studio/Farol de Inverno", "AppData/LocalLow/Farol de Inverno", "Documents/Farol de Inverno" }
                .Select(path => At($"{Own}/drive_c/users/person/{path}")).Order(),
            found.Select(folder => folder.Path).Order());
    }

    [Fact]
    public void A_prefix_that_is_the_default_one_is_shared_even_when_the_game_names_it()
    {
        Folder($"{Own}/drive_c/users/person/Saved Games/Farol de Inverno");
        Folder($"{Own}/drive_c/users/person/Saved Games/Another Game");
        Json(Heroic + "config.json", new { defaultSettings = new { winePrefix = At(Own) } });
        Configure("Sugar", At(Own));

        var found = Assert.Single(Of("Sugar"));
        Assert.Equal((At($"{Own}/drive_c/users/person/Saved Games/Farol de Inverno"), false), (found.Path, found.IsExclusive));
    }

    [Fact]
    public void The_wine_folder_of_the_person_is_shared()
    {
        Folder("home/.wine/drive_c/users/person");
        Configure("Sugar", At("home/.wine"));

        Assert.Empty(Of("Sugar"));
    }

    [Fact]
    public void A_prefix_that_another_game_uses_is_shared()
    {
        Folder($"{Own}/drive_c/users/person/Documents/My Games/Farol de Inverno");
        Configure("Sugar", At(Own));
        Configure("Other", At(Own) + "/");

        Assert.False(Assert.Single(Of("Sugar")).IsExclusive);
    }

    [Fact]
    public void When_the_configuration_of_another_game_cannot_be_read_the_prefix_is_taken_as_shared()
    {
        Folder($"{Own}/drive_c/users/person");
        Configure("Sugar", At(Own));
        Write(Heroic + "GamesConfig/Other.json", "{");

        Assert.Empty(Of("Sugar"));
        AssertLogged();
    }

    [Theory]
    [InlineData("{")]
    [InlineData("[]")]
    [InlineData("""{"Sugar":{"winePrefix":7}}""")]
    [InlineData("""{"Sugar":{"winePrefix":"relative/path"}}""")]
    [InlineData("""{"Sugar":{"winePrefix":"/nowhere/at/all"}}""")]
    public void A_broken_or_wrong_configuration_does_not_stop_the_other_searches(string text)
    {
        var install = Folder("home/Games/Farol de Inverno");
        Write(Heroic + "GamesConfig/Sugar.json", text);

        Assert.Equal([new SaveFolder(install, true)], Of("Sugar", install));
    }

    [Theory]
    [InlineData("home")]
    [InlineData("")]
    public void A_prefix_that_holds_the_folders_of_the_person_or_is_a_root_is_ignored(string prefix)
    {
        Folder("home/Documents");
        Folder("home/drive_c/users/person/Documents/Farol de Inverno");
        Folder("drive_c/users/person/Documents/Farol de Inverno");
        Configure("Sugar", prefix.Length == 0 ? Path.GetPathRoot(Root)! : At(prefix));

        Assert.Empty(Of("Sugar"));
    }

    [Fact]
    public void Links_inside_the_prefix_are_never_followed()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Creating links needs a right that Windows does not give by default.");
        var user = Folder($"{Own}/drive_c/users/steamuser");
        Folder("home/outside");
        Directory.CreateSymbolicLink(At($"{Own}/drive_c/users/person"), At("home/outside"));
        // As umu does with Proton.
        Directory.CreateSymbolicLink(At($"{Own}/pfx"), At(Own));
        Configure("Sugar", At(Own));

        Assert.Equal([new SaveFolder(user, true)], Of("Sugar"));
    }

    [Theory]
    [InlineData("../Sugar")]
    [InlineData("a/b")]
    public void A_name_that_is_a_path_is_not_looked_up(string name)
    {
        Folder($"{Own}/drive_c/users/person");
        Json(Heroic + "Sugar.json", new Dictionary<string, object> { [name] = new { winePrefix = At(Own) } });
        Json(Heroic + "GamesConfig/a/b.json", new Dictionary<string, object> { [name] = new { winePrefix = At(Own) } });

        Assert.Empty(Of(name));
    }

    [Fact]
    public void A_save_that_changed_in_a_prefix_of_one_game_is_sent_and_in_a_shared_one_it_is_asked()
    {
        var saves = Folder($"{Own}/drive_c/users/person/AppData/Local/Farol de Inverno/Saved");
        Configure("Sugar", At(Own));
        var game = Game("Sugar", "/pc/nowhere");
        var finder = new SaveFinder(Folders(), Log);

        var before = finder.Snapshot(game, Token);
        File.WriteAllBytes(Path.Combine(saves, "slot.sav"), [1, 2, 3]);
        Assert.Equal(SaveAction.Send, new SaveKeeper(finder).Decide(game, before, finder.Snapshot(game, Token)).Action);

        Configure("Other", At(Own));
        File.Delete(Path.Combine(saves, "slot.sav"));
        before = finder.Snapshot(game, Token);
        File.WriteAllBytes(Path.Combine(saves, "slot.sav"), [1, 2, 3]);
        Assert.Equal(SaveAction.Ask, new SaveKeeper(finder).Decide(game, before, finder.Snapshot(game, Token)).Action);
    }

    private void Configure(string game, string prefix) =>
        Json($"{Heroic}GamesConfig/{game}.json", new Dictionary<string, object> { [game] = new { winePrefix = prefix }, ["version"] = "v0" });

    private static LocalGame Game(string app, string path) =>
        new(Guid.NewGuid(), "Farol de Inverno", GameStore.Heroic, path, null, null, false, LocalGameStatus.InLibrary)
        {
            Heroic = new HeroicGame(HeroicRunner.Legendary, app),
        };

    private SystemSaveFolders Folders() => new(new NoPlaces(), () => [], new UserFolders([], Home.Root), Log);

    private IReadOnlyList<SaveFolder> Of(string app, string path = "/pc/nowhere") => Folders().Of(Game(app, path));

    private sealed class NoPlaces : IPlaces
    {
        public IReadOnlyList<SearchPlace> Current() => [];
    }
}
