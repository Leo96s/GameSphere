using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.ViewModels;

namespace GameSphere_desktop.Tests.Saves;

internal sealed class FakeSaveFolders(params SaveFolder[] folders) : ISaveFolders
{
    public List<SaveFolder> Folders { get; } = [.. folders];

    /// <summary>Runs before each reading of the folders.</summary>
    public Action? OnRead { get; set; }

    public IReadOnlyList<SaveFolder> Of(LocalGame game)
    {
        OnRead?.Invoke();
        return [.. Folders];
    }
}

public sealed class SaveFinderTests : DiscoveryTest
{
    private readonly FakeSaveFolders _folders = new();

    public SaveFinderTests() => _folders.Folders.Add(new SaveFolder(Folder("disk/own"), true));

    private static LocalGame Game(SaveChoice? choice = null) =>
        new(Guid.NewGuid(), "Game", GameStore.Steam, "/games/game", null, null, false, LocalGameStatus.InLibrary) { SaveChoice = choice };

    private SaveFinder Finder => new(_folders, Log);

    private IReadOnlyList<SaveCandidate> After(Action play)
    {
        var finder = Finder;
        var before = finder.Snapshot(Game());
        play();
        return finder.Candidates(before, finder.Snapshot(Game()));
    }

    private SaveDecision Decide(Action play, SaveChoice? choice = null)
    {
        var finder = Finder;
        var game = Game(choice);
        var before = finder.Snapshot(game);
        play();
        return new SaveKeeper(finder).Decide(game, before, finder.Snapshot(game));
    }

    [Fact]
    public void New_and_changed_files_are_candidates()
    {
        var changed = Write("disk/own/changed.dat", "one");
        var touched = Write("disk/own/touched.dat", "one");
        Write("disk/own/same.dat", "one");

        var candidates = After(() =>
        {
            Write("disk/own/changed.dat", "longer");
            File.SetLastWriteTimeUtc(touched, DateTime.UtcNow.AddMinutes(1));
            Write("disk/own/sub/new.dat", "new");
        });

        Assert.Equal([changed, At("disk/own/sub/new.dat"), touched], candidates.Select(found => found.Path).Order(StringComparer.Ordinal));
    }

    [Theory]
    [InlineData("Cache/a.sav")]
    [InlineData("LOGS/a.sav")]
    [InlineData("AppData/Local/Temp/a.sav")]
    [InlineData("AppData/Local/Microsoft/a.sav")]
    [InlineData("Rockstar Games/Launcher/a.sav")]
    [InlineData("Social Club/launcher/a.sav")]
    [InlineData("KRLauncher/a.sav")]
    [InlineData("a.LOG")]
    [InlineData("a.ini")]
    [InlineData("a.png")]
    [InlineData("a.zip")]
    [InlineData("Settings.dat")]
    [InlineData("config_1.json")]
    [InlineData("options.sav")]
    [InlineData("Player.log")]
    [InlineData("steam_autocloud.vdf")]
    public void Some_files_are_never_saves(string name)
        => Assert.Empty(After(() => Write($"disk/own/{name}", "data")));

    [Fact]
    public void Empty_large_and_refused_files_are_left_out()
    {
        var candidates = After(() =>
        {
            Write("disk/own/empty.sav", "");
            Enlarge(Write("disk/own/large.sav", "x"), 50L * 1024 * 1024 + 1);
            Write("disk/own/program.sav", "MZ\0\0");
            Write("disk/own/zip.sav", new byte[] { 0x50, 0x4B, 0x03, 0x04 });
            Write("disk/own/good.sav", "data");
        });

        Assert.Equal(At("disk/own/good.sav"), Assert.Single(candidates).Path);
    }

    [Theory]
    [InlineData("a.sl2", true)]
    [InlineData("a.rvdata2", true)]
    [InlineData("SaveData.Nuts", true)]
    [InlineData("GameSave_00", true)]
    [InlineData("save01.bin", true)]
    [InlineData("SRDR30000", true)]
    [InlineData("SGTA50000", true)]
    [InlineData("USR-DATA", true)]
    [InlineData("saves/profile.bin", true)]
    [InlineData("SaveGames/profile.bin", true)]
    [InlineData("Saved Games/profile.bin", false)]
    [InlineData("profile.bin", false)]
    [InlineData("unsaved.bin", false)]
    public void Signs_of_a_save(string name, bool hasSign)
        => Assert.Equal(hasSign, Assert.Single(After(() => Write($"disk/own/{name}", "data"))).HasSign);

    [Fact]
    public void Links_are_not_followed()
    {
        OnlyOnLinux("Making links on Windows needs a permission.");
        Write("home/private/a.sav", "data");
        var file = Write("home/b.sav", "data");

        var candidates = After(() =>
        {
            Directory.CreateSymbolicLink(At("disk/own/linked"), At("home/private"));
            File.CreateSymbolicLink(At("disk/own/linked.sav"), file);
        });

        Assert.Empty(candidates);
    }

    [Fact]
    public void Only_12_levels_are_read()
    {
        var candidates = After(() =>
        {
            Write("disk/own/" + string.Concat(Enumerable.Repeat("d/", 11)) + "near.sav", "data");
            Write("disk/own/" + string.Concat(Enumerable.Repeat("d/", 12)) + "far.sav", "data");
        });

        Assert.EndsWith("near.sav", Assert.Single(candidates).Path);
    }

    [Fact]
    public void A_game_with_too_many_files_has_no_candidates()
    {
        for (var i = 0; i < 20_000; i++)
        {
            Write($"disk/own/many/{i}.bin", "");
        }

        Assert.Empty(After(() => Write("disk/own/a.sav", "data")));
    }

    [Fact]
    public void One_candidate_with_a_sign_in_a_folder_of_the_game_is_sent()
    {
        var decision = Decide(() => Write("disk/own/a.sav", "data"));

        Assert.Equal((SaveAction.Send, At("disk/own/a.sav")), (decision.Action, decision.Path));
    }

    [Fact]
    public void One_candidate_in_a_shared_folder_is_asked_about()
    {
        _folders.Folders.Add(new SaveFolder(Folder("home/Documents/Game"), false));

        var decision = Decide(() => Write("home/Documents/Game/a.sav", "data"));

        Assert.Equal(SaveAction.Ask, decision.Action);
    }

    [Fact]
    public void A_question_has_the_signed_ones_first_and_at_most_20()
    {
        var decision = Decide(() =>
        {
            for (var i = 0; i < 25; i++)
            {
                Write($"disk/own/{i}.bin", "data");
            }

            Write("disk/own/a.sav", "data");
            Write("disk/own/b.sav", "data");
        });

        Assert.Equal(SaveAction.Ask, decision.Action);
        Assert.Equal(20, decision.Candidates!.Count);
        Assert.Equal([true, true, false], decision.Candidates.Take(3).Select(found => found.HasSign));
    }

    [Fact]
    public void Without_a_sign_nothing_happens()
        => Assert.Equal(SaveAction.Nothing, Decide(() => Write("disk/own/a.bin", "data")).Action);

    [Fact]
    public void A_game_without_saves_is_left_alone()
        => Assert.Equal(SaveAction.Nothing, Decide(() => Write("disk/own/a.sav", "data"), new SaveChoice(SaveChoiceKind.None, null)).Action);

    [Fact]
    public void A_chosen_file_is_followed_by_its_name_with_other_numbers()
    {
        var chosen = Write("home/elsewhere/slot1.dat", "data");
        var choice = new SaveChoice(SaveChoiceKind.File, chosen);

        var decision = Decide(
            () =>
            {
                Write("home/elsewhere/slot12.dat", "older");
                File.SetLastWriteTimeUtc(At("home/elsewhere/slot12.dat"), DateTime.UtcNow.AddMinutes(-5));
                Write("home/elsewhere/slot3.dat", "newer");
                Write("home/elsewhere/other.dat", "data");
                Write("disk/own/a.sav", "data");
            },
            choice);

        Assert.Equal((SaveAction.Send, At("home/elsewhere/slot3.dat")), (decision.Action, decision.Path));
        Assert.Equal(SaveAction.Nothing, Decide(() => Write("disk/own/b.sav", "data"), choice).Action);
    }

    [Theory]
    // As The Last of Us, with a folder for each slot, inside the folders of the game and out of them.
    [InlineData("disk/own/SAVEFILE01", "disk/own/SAVEFILE0A", true)]
    [InlineData("home/elsewhere/SAVEFILE01", "home/elsewhere/SAVEFILE0A", true)]
    [InlineData("home/elsewhere/SAVEFILE01", "home/elsewhere/AUTOSAVE01", false)]
    [InlineData("home/elsewhere/SAVEFILE01", "home/elsewhere/SAVEFILES", false)]
    [InlineData("home/elsewhere/SAVEFILE01", "home/other/SAVEFILE02", false)]
    // Names that are only a number can be of different people.
    [InlineData("home/elsewhere/7656", "home/elsewhere/7657", false)]
    public void A_chosen_file_is_followed_to_the_folder_of_another_slot(string chosenFolder, string playedFolder, bool isFollowed)
    {
        var choice = new SaveChoice(SaveChoiceKind.File, Write(chosenFolder + "/USR-DATA", "data"));
        var played = playedFolder + "/USR-DATA";

        var decision = Decide(() => Write(played, "played"), choice);

        Assert.Equal(isFollowed ? (SaveAction.Send, At(played)) : (SaveAction.Nothing, null), (decision.Action, decision.Path));
    }

    [Fact]
    public void Folders_of_a_steam_game_are_its_own_and_shared_ones_need_its_name()
    {
        var install = Folder("disk/SteamLibrary/steamapps/common/HadesGame");
        Write("disk/SteamLibrary/steamapps/appmanifest_1145360.acf", "\"AppState\"{}");
        var prefix = Folder("disk/SteamLibrary/steamapps/compatdata/1145360/pfx/drive_c/users/steamuser");
        Write("home/.local/share/Steam/steamapps/libraryfolders.vdf",
            $"\"libraryfolders\"{{\"0\"{{\"path\" \"{At("disk/SteamLibrary").Replace("\\", "\\\\")}\"}}}}");
        var remote = Folder("home/.local/share/Steam/userdata/42/1145360/remote");
        var documents = Folder("home/Documents/My Games/Hades Game");
        var config = Folder("home/.config/Studio/Hades");
        var hidden = Folder("home/.hades");
        Folder("home/Documents/Studio/Deeper/Hades");
        Folder("home/Documents/Other");
        var user = new UserFolders([At("home/Documents"), At("home/.config")], At("home"));
        var folders = new SystemSaveFolders(new FakePlaces(Home, Disk), () => [], user, Log);
        var game = Game() with { Title = "Hades", Path = install, SteamAppId = 1145360 };

        var found = folders.Of(game);

        Assert.Equal(new[] { install, prefix, remote }.Order(), found.Where(folder => folder.IsExclusive).Select(folder => folder.Path).Order());
        Assert.Equal(new[] { documents, config, hidden }.Order(), found.Where(folder => !folder.IsExclusive).Select(folder => folder.Path).Order());
    }

    [Fact]
    public void A_shortcut_has_no_folder_of_its_own_and_a_short_name_matches_nothing()
    {
        var program = Program("disk/Tools/ab.exe");
        Folder("home/Documents/ab");
        var folders = new SystemSaveFolders(new FakePlaces(Home, Disk), () => [], new UserFolders([At("home/Documents")], null), Log);

        Assert.Empty(folders.Of(Game() with { Title = "Ab", Path = program, IsProgram = true }));
    }
}
