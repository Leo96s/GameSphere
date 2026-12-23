using System.Text;
using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Tests.Discovery;

public sealed class SteamSourceTests : DiscoveryTest
{
    private const string Native = "home/.local/share/Steam";
    private const string Flatpak = "home/.var/app/com.valvesoftware.Steam/.local/share/Steam";
    private const string Windows = "disk/Program Files (x86)/Steam";

    private SteamSource Source => field ??= new SteamSource(Log);

    [Theory]
    [InlineData(Native)]
    [InlineData(Flatpak)]
    [InlineData(Windows)]
    [InlineData("disk/SteamLibrary")]
    [InlineData("disk/Any name")]
    public void Finds_games_in_every_kind_of_install(string library)
    {
        Install(library, 10, "Hollow Night");

        var game = Assert.Single(Search(Source, Home, Disk));

        Assert.Equal(new FoundGame("Hollow Night", GameStore.Steam, At(library + "/steamapps/common/Hollow Night"), 10, null, false), game);
        Assert.Empty(Log.Entries);
    }

    [Fact]
    public void Does_not_look_for_libraries_below_the_first_level_of_a_disk()
    {
        Install("disk/a/SteamLibrary", 10, "Too deep");

        Assert.Empty(Search(Source, Disk));
    }

    [Theory]
    [InlineData("4", true)]
    [InlineData("6", true)]
    [InlineData("1028", true)]
    [InlineData("2", false)]
    [InlineData("1026", false)]
    [InlineData("0", false)]
    [InlineData("", false)]
    [InlineData("four", false)]
    public void Only_counts_complete_installs(string flags, bool counts)
    {
        Install(Native, 10, "Game", flags);

        Assert.Equal(counts ? 1 : 0, Search(Source, Home).Count);
    }

    [Theory]
    [InlineData("Missing")]
    [InlineData("..")]
    [InlineData(".")]
    [InlineData("../../../../outside")]
    [InlineData(@"..\..\..\..\outside")]
    public void Skips_a_manifest_whose_folder_is_not_in_common(string folder)
    {
        Folder("home/outside");
        Folder("outside");
        Folder(Native + "/steamapps/common");
        Write(Native + "/steamapps/appmanifest_10.acf", SteamFiles.Manifest(10, "Game", folder));

        Assert.Empty(Search(Source, Home));
    }

    [Fact]
    public void Follows_the_libraries_file_to_another_disk_and_counts_each_game_there_once()
    {
        Folder(Native + "/steamapps");
        Install("disk/deep/down/Library", 20, "Far away");
        Write(Native + "/steamapps/libraryfolders.vdf", SteamFiles.Libraries(At(Native), At("disk/deep/down/Library"), At("disk/gone")));

        var game = Assert.Single(Search(Source, Home, Disk));

        Assert.Equal("Far away", game.Title);
    }

    [Fact]
    public void Reads_the_old_form_of_the_libraries_file()
    {
        Folder(Native + "/steamapps");
        Install("disk/deep/Library", 20, "Old");
        var path = At("disk/deep/Library").Replace(@"\", @"\\");
        Write(Native + "/steamapps/libraryfolders.vdf", $"\"LibraryFolders\" {{ \"TimeNextStatsReport\" \"1\" \"1\" \"{path}\" }}");

        Assert.Equal(["Old"], Titles(Search(Source, Home, Disk)));
    }

    [Fact]
    public void A_broken_libraries_file_does_not_hide_the_main_library()
    {
        Install(Native, 10, "Main");
        Write(Native + "/steamapps/libraryfolders.vdf", "\"libraryfolders\" { \"0\" {");

        Assert.Equal(["Main"], Titles(Search(Source, Home)));
        AssertLogged();
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a manifest at all")]
    [InlineData("\"AppState\" { \"appid\" \"11\" \"name\" \"Cut")]
    [InlineData("\"AppState\" { \"appid\" \"11\" \"name\" \"Cut\" \"installdir\" \"Good\" \"StateFlags\" \"4\"")]
    [InlineData("\"AppState\" { \"appid\" \"99999999999999\" \"name\" \"Big\" \"installdir\" \"Good\" \"StateFlags\" \"4\" }")]
    [InlineData("\"AppState\" { \"appid\" \"-5\" \"name\" \"Negative\" \"installdir\" \"Good\" \"StateFlags\" \"4\" }")]
    [InlineData("\"AppState\" { \"appid\" \"11\" \"installdir\" \"Good\" \"StateFlags\" \"4\" }")]
    [InlineData("} } }")]
    [InlineData("\0\0\0\0")]
    public void A_broken_manifest_is_logged_and_does_not_stop_the_others(string text)
    {
        Install(Native, 10, "Good");
        Write(Native + "/steamapps/appmanifest_11.acf", text);

        Assert.Equal(["Good"], Titles(Search(Source, Home)));
        AssertLogged();
    }

    [Fact]
    public void What_is_logged_does_not_have_the_path_of_the_person()
    {
        Write(Native + "/steamapps/appmanifest_11.acf", "{");

        Search(Source, Home);

        Assert.All(Log.Entries, entry => Assert.DoesNotContain(Root, entry.Where));
        AssertLogged();
    }

    [Theory]
    [InlineData(MaxFileBytes, true)]
    [InlineData(MaxFileBytes + 1, false)]
    public void Reads_files_up_to_16_MB(int size, bool counts)
    {
        Install(Native, 10, "Good");
        Install(Native, 11, "Big");
        var manifest = SteamFiles.Manifest(11, "Big", "Big");
        Write(Native + "/steamapps/appmanifest_11.acf", manifest + new string(' ', size - Encoding.UTF8.GetByteCount(manifest)));

        Assert.Equal(counts ? ["Big", "Good"] : ["Good"], Titles(Search(Source, Home)));
        Assert.Equal(counts, Log.Entries.Count == 0);
    }

    [Theory]
    [InlineData(60, true)]
    [InlineData(70, false)]
    [InlineData(100_000, false)]
    public void Reads_files_up_to_64_levels(int levels, bool counts)
    {
        Install(Native, 10, "Good");
        Install(Native, 11, "Deep");
        var nested = string.Concat(Enumerable.Repeat("\"a\" { ", levels)) + string.Concat(Enumerable.Repeat("} ", levels));
        Write(Native + "/steamapps/appmanifest_11.acf", SteamFiles.Manifest(11, "Deep", "Deep") + nested);

        Assert.Equal(counts ? ["Deep", "Good"] : ["Good"], Titles(Search(Source, Home)));
    }

    [Theory]
    [InlineData(28)]
    [InlineData(29)]
    public void Leaves_out_what_is_not_a_game_and_says_so(int version)
    {
        (int Id, string Type)[] apps =
            [(1, "game"), (2, "Game"), (3, "demo"), (4, "BETA"), (5, "Tool"), (6, "application"), (7, "music"), (8, "dlc"), (9, "video"), (12, "config")];
        foreach (var (id, _) in apps)
        {
            Install(Native, id, "App " + id);
        }

        Write(Native + "/appcache/appinfo.vdf", SteamFiles.AppInfo(version, [(777, "game"), .. apps]));

        Assert.Equal(["App 1", "App 2", "App 3", "App 4"], Titles(Search(Source, Home)));
        Assert.Equal(["App 12", "App 5", "App 6", "App 7", "App 8", "App 9"], Source.LeftOut);
        Assert.Empty(Log.Entries);
    }

    [Theory]
    [InlineData(28)]
    [InlineData(29)]
    public void The_type_wins_over_the_name(int version)
    {
        Install(Native, 10, "Proton Runner");
        Write(Native + "/appcache/appinfo.vdf", SteamFiles.AppInfo(version, (10, "game")));

        Assert.Equal(["Proton Runner"], Titles(Search(Source, Home)));
    }

    [Fact]
    public void Without_types_the_known_programs_are_left_out_by_name()
    {
        string[] programs = ["Proton 9.0", "Proton Experimental", "Steam Linux Runtime 3.0 (sniper)", "Steamworks Common Redistributables", "Wallpaper Engine"];
        for (var i = 0; i < programs.Length; i++)
        {
            Install(Native, 100 + i, programs[i], folder: "p" + i);
        }

        Install(Native, 10, "Real game");

        Assert.Equal(["Real game"], Titles(Search(Source, Home)));
        Assert.Equal(programs.Order(StringComparer.OrdinalIgnoreCase), Source.LeftOut);
    }

    [Fact]
    public void An_app_missing_from_the_types_is_judged_by_its_name()
    {
        Install(Native, 10, "New game");
        Install(Native, 11, "Proton 11");
        Write(Native + "/appcache/appinfo.vdf", SteamFiles.AppInfo(29, (500, "tool")));

        Assert.Equal(["New game"], Titles(Search(Source, Home)));
        Assert.Equal(["Proton 11"], Source.LeftOut);
    }

    [Theory]
    [InlineData(28, 6)]
    [InlineData(28, 30)]
    [InlineData(28, 100)]
    [InlineData(29, 6)]
    [InlineData(29, 12)]
    [InlineData(29, 100)]
    public void Types_cut_short_do_not_stop_the_search(int version, int length)
    {
        Install(Native, 10, "Game");
        Install(Native, 11, "Proton 9");
        Write(Native + "/appcache/appinfo.vdf", SteamFiles.AppInfo(version, (10, "game"), (11, "tool"))[..length]);

        Assert.Equal(["Game"], Titles(Search(Source, Home)));
        AssertLogged();
    }

    [Fact]
    public void Every_possible_cut_of_the_types_still_finds_the_games()
    {
        Install(Native, 10, "Game");
        foreach (var version in new[] { 28, 29 })
        {
            var whole = SteamFiles.AppInfo(version, (9, "tool"), (10, "game"));
            for (var length = 0; length < whole.Length; length++)
            {
                Write(Native + "/appcache/appinfo.vdf", whole[..length]);
                Assert.Equal(["Game"], Titles(Search(Source, Home)));
            }
        }
    }

    [Theory]
    [InlineData(uint.MaxValue)]
    [InlineData(0u)]
    [InlineData(60u)]
    public void An_impossible_size_in_the_types_is_refused(uint size)
    {
        Install(Native, 10, "Game");
        var bytes = SteamFiles.AppInfo(28, (10, "tool"));
        BitConverter.GetBytes(size).CopyTo(bytes, 12);
        Write(Native + "/appcache/appinfo.vdf", bytes);

        Assert.Equal(["Game"], Titles(Search(Source, Home)));
        AssertLogged();
    }

    [Fact]
    public void Unknown_types_version_falls_back_to_names()
    {
        Install(Native, 10, "Game");
        Write(Native + "/appcache/appinfo.vdf", SteamFiles.AppInfo(27, (10, "tool")));

        Assert.Equal(["Game"], Titles(Search(Source, Home)));
        AssertLogged();
    }

    [Fact]
    public void Types_larger_than_512_MB_are_not_read()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows reserves the whole 512 MB on disk; Linux keeps the file sparse.");
        Install(Native, 10, "Game");
        Enlarge(Write(Native + "/appcache/appinfo.vdf", SteamFiles.AppInfo(28, (10, "tool"))), (512L * 1024 * 1024) + 1);

        Assert.Equal(["Game"], Titles(Search(Source, Home)));
        AssertLogged();
    }

    [Fact]
    public void Time_played_is_of_the_most_recent_account()
    {
        Install(Native, 10, "Game");
        Write(Native + "/config/loginusers.vdf", SteamFiles.LoginUsers((1, false), (2, true)));
        Write(Native + "/userdata/1/config/localconfig.vdf", SteamFiles.LocalConfig((10, "999")));
        Write(Native + "/userdata/2/config/localconfig.vdf", SteamFiles.LocalConfig((10, "50")));

        Assert.Equal(50, Assert.Single(Search(Source, Home)).Minutes);
    }

    [Fact]
    public void Time_played_is_unknown_with_many_accounts_and_none_marked()
    {
        Install(Native, 10, "Game");
        Write(Native + "/config/loginusers.vdf", SteamFiles.LoginUsers((1, false), (2, false)));
        Write(Native + "/userdata/1/config/localconfig.vdf", SteamFiles.LocalConfig((10, "999")));
        Write(Native + "/userdata/2/config/localconfig.vdf", SteamFiles.LocalConfig((10, "50")));

        Assert.Null(Assert.Single(Search(Source, Home)).Minutes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("\"users\" { broken")]
    public void Without_a_usable_accounts_file_only_a_single_account_counts(string? loginUsers)
    {
        Install(Native, 10, "Game");
        Write(Native + "/userdata/1/config/localconfig.vdf", SteamFiles.LocalConfig((10, "30")));
        if (loginUsers is not null)
        {
            Write(Native + "/config/loginusers.vdf", loginUsers);
        }

        Assert.Equal(30, Assert.Single(Search(Source, Home)).Minutes);

        Write(Native + "/userdata/2/config/localconfig.vdf", SteamFiles.LocalConfig((10, "40")));
        Assert.Null(Assert.Single(Search(Source, Home)).Minutes);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("-2147483648")]
    [InlineData("99999999999999999999999")]
    [InlineData("2147483648")]
    [InlineData("1e300")]
    [InlineData("NaN")]
    [InlineData("Infinity")]
    [InlineData("")]
    [InlineData("many")]
    public void An_impossible_time_played_is_unknown(string playtime)
    {
        Install(Native, 10, "Game");
        Write(Native + "/userdata/1/config/localconfig.vdf", SteamFiles.LocalConfig((10, playtime)));

        Assert.Null(Assert.Single(Search(Source, Home)).Minutes);
    }

    [Fact]
    public void Time_played_is_the_largest_of_the_installs()
    {
        Install(Native, 10, "Game");
        Write(Native + "/userdata/1/config/localconfig.vdf", SteamFiles.LocalConfig((10, "30")));
        Install(Flatpak, 11, "Other");
        Write(Flatpak + "/userdata/1/config/localconfig.vdf", SteamFiles.LocalConfig((10, "70"), (11, "5")));
        Folder(Windows + "/steamapps");
        Write(Windows + "/userdata/1/config/localconfig.vdf", SteamFiles.LocalConfig((10, "40")));

        var games = Search(Source, Home, Disk);

        Assert.Equal(70, games.Single(game => game.SteamAppId == 10).Minutes);
        Assert.Equal(5, games.Single(game => game.SteamAppId == 11).Minutes);
    }

    [Fact]
    public void A_broken_time_file_leaves_the_time_unknown()
    {
        Install(Native, 10, "Game");
        Write(Native + "/userdata/1/config/localconfig.vdf", SteamFiles.LocalConfig((10, "30"))[..^6]);

        Assert.Null(Assert.Single(Search(Source, Home)).Minutes);
        AssertLogged();
    }

    [Fact]
    public void Games_added_by_hand_need_a_program_and_confirmation()
    {
        var program = Program("home/games/My Game/run.exe");
        Folder(Native + "/steamapps");
        Write(Native + "/userdata/1/config/shortcuts.vdf", SteamFiles.Shortcuts(
            ("Quoted", $"\"{program}\" --windowed"), ("Plain", program), ("Gone", At("home/games/gone.exe")), ("", program)));

        var games = Search(Source, Home);

        Assert.Equal(["Plain", "Quoted"], Titles(games));
        Assert.All(games, game =>
        {
            Assert.True(game.NeedsConfirmation);
            Assert.True(game.IsProgram);
            Assert.Null(game.SteamAppId);
            Assert.Equal(program, game.Path);
        });
    }

    [Fact]
    public void Games_added_by_hand_are_of_the_most_recent_account()
    {
        var program = Program("home/games/run.exe");
        Folder(Native + "/steamapps");
        Write(Native + "/config/loginusers.vdf", SteamFiles.LoginUsers((1, true), (2, false)));
        Write(Native + "/userdata/1/config/shortcuts.vdf", SteamFiles.Shortcuts(("Mine", program)));
        Write(Native + "/userdata/2/config/shortcuts.vdf", SteamFiles.Shortcuts(("Theirs", program)));

        Assert.Equal(["Mine"], Titles(Search(Source, Home)));
    }

    [Fact]
    public void Every_possible_cut_of_the_shortcuts_still_finds_the_other_games()
    {
        Install(Native, 10, "Game");
        var whole = SteamFiles.Shortcuts(("Mine", Program("home/games/run.exe")));
        for (var length = 0; length < whole.Length; length++)
        {
            Write(Native + "/userdata/1/config/shortcuts.vdf", whole[..length]);
            Assert.Equal(["Game"], Titles(Search(Source, Home)));
        }

        AssertLogged();
    }

    [Fact]
    public void Shortcuts_nested_without_end_are_refused()
    {
        Install(Native, 10, "Game");
        Write(Native + "/userdata/1/config/shortcuts.vdf", new byte[1_000_000]);

        Assert.Equal(["Game"], Titles(Search(Source, Home)));
        AssertLogged();
    }

    private void Install(string library, int id, string name, string flags = "4", string? folder = null)
    {
        Folder($"{library}/steamapps/common/{folder ?? name}");
        Write($"{library}/steamapps/appmanifest_{id}.acf", SteamFiles.Manifest(id, name, folder ?? name, flags));
    }
}
