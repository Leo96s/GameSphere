using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Tracking;

public sealed class GameRecogniserTests : DiscoveryTest
{
    private readonly GameRecogniser _recogniser = new();

    private static LocalGame Game(string path, int? appId = null, bool isProgram = false, LocalGameStatus status = LocalGameStatus.InLibrary) =>
        new(Guid.NewGuid(), "Game", GameStore.Steam, path, appId, null, false, status) { IsProgram = isProgram };

    private static RunningProgram Running(string? path, params string[] arguments) => new(1, path, arguments);

    private static RunningProgram Steam(int appId) =>
        Running("/steam/reaper", "/steam/reaper", "SteamLaunch", $"AppId={appId}", "--", "/steam/proton");

    private Guid[] Open(LocalGame[] games, params RunningProgram[] programs) => [.. _recogniser.OpenGames(programs, games)];

    [Fact]
    public void The_number_of_steam_launch_tells_the_game()
    {
        var game = Game(Folder("disk/Celeste"), 504230);

        Assert.Equal([game.Id], Open([game], Steam(504230)));
        Assert.Empty(Open([game], Steam(1)));
        Assert.Empty(Open([game], Running("/usr/bin/echo", "echo", "AppId=504230")));
    }

    [Theory]
    [InlineData(LocalGameStatus.Skipped)]
    [InlineData(LocalGameStatus.ToValidate)]
    public void A_skipped_game_or_one_to_validate_is_not_followed(LocalGameStatus status)
    {
        var game = Game(Folder("disk/Celeste"), 504230, status: status);

        Assert.Empty(Open([game], Steam(504230), Running(Program("disk/Celeste/Celeste.exe"))));
    }

    [Fact]
    public void A_program_inside_the_most_specific_folder_is_that_game()
    {
        var outer = Game(Folder("disk/Collection"));
        var inner = Game(Folder("disk/Collection/Inner"));

        Assert.Equal([inner.Id], Open([outer, inner], Running(Program("disk/Collection/Inner/bin/game.exe"))));
        Assert.Equal([outer.Id], Open([outer, inner], Running(Program("disk/Collection/game.exe"))));
    }

    [Fact]
    public void Links_to_the_folder_are_followed()
    {
        OnlyOnLinux("Making links on Windows needs a permission.");
        var game = Game(At("home/link"));
        var program = Program("disk/Real/game");
        Directory.CreateSymbolicLink(At("home/link"), At("disk/Real"));

        Assert.Equal([game.Id], Open([game], Running(program)));
    }

    [Theory]
    [InlineData("unins000.exe")]
    [InlineData("Setup.exe")]
    [InlineData("vcredist_x64.exe")]
    [InlineData("DXSETUP.exe")]
    [InlineData("UnityCrashHandler64.exe")]
    [InlineData("CrashReportClient.exe")]
    [InlineData("crashpad_handler")]
    [InlineData("Launcher.exe")]
    [InlineData("GameLauncher.exe")]
    [InlineData("EpicWebHelper.exe")]
    [InlineData("steamwebhelper")]
    public void Installers_crashes_and_launchers_are_not_the_game(string name)
    {
        var game = Game(Folder("disk/Game"), 7);

        Assert.Empty(Open([game], Running(Program($"disk/Game/{name}"))));
        // Steam says which game it is, whatever the program is called.
        Assert.Equal([game.Id], Open([game], Steam(7)));
    }

    [Fact]
    public void A_windows_path_under_wine_on_z_is_the_path_of_this_pc()
    {
        OnlyOnLinux("Z: is how Wine sees Linux.");
        var game = Game(Folder("disk/Games/Hades"));
        var path = Program("disk/Games/Hades/x64/Hades.exe");

        Assert.Equal([game.Id], Open([game], Running("/usr/lib/wine/wine64-preloader", "Z:" + path.Replace('/', '\\'))));
    }

    [Fact]
    public void Another_letter_is_the_only_game_whose_folder_ends_like_that()
    {
        var game = Game(Folder("disk/SteamLibrary/common/Hades"));
        var wine = Running("/usr/bin/wine", @"D:\steamlibrary\common\hades\x64\Hades.exe");
        var twin = Game(Folder("home/SteamLibrary/common/Hades"));

        Assert.Equal([game.Id], Open([game], wine));
        Assert.Empty(Open([game, twin], wine));
    }

    [Fact]
    public void A_shortcut_is_only_its_own_program()
    {
        var program = Program("disk/Tools/game.exe");
        var game = Game(program, isProgram: true);

        Assert.Equal([game.Id], Open([game], Running(program)));
        Assert.Empty(Open([game], Running(Program("disk/Tools/other.exe"))));
    }

    [Theory]
    [InlineData("flatpak")]
    [InlineData("wine64")]
    [InlineData("proton")]
    [InlineData("python3")]
    [InlineData("java")]
    [InlineData("bash")]
    [InlineData("steam")]
    [InlineData("heroic")]
    [InlineData("lutris")]
    [InlineData("explorer.exe")]
    public void A_shared_program_never_tells_the_game(string name)
    {
        var program = Program($"disk/bin/{name}");

        Assert.Empty(Open([Game(program, isProgram: true)], Running(program)));
    }

    [Fact]
    public void The_same_game_in_two_programs_is_one_and_two_games_are_two()
    {
        var first = Game(Folder("disk/One"), 1);
        var second = Game(Folder("disk/Two"));

        var open = Open([first, second], Steam(1), Running(Program("disk/One/a.exe")), Running(Program("disk/Two/b.exe")), Running(null));

        Assert.Equal(new[] { first.Id, second.Id }.Order(), open.Order());
    }

    [Fact]
    public void Programs_are_read_from_proc_and_the_ones_that_cannot_be_seen_are_skipped()
    {
        OnlyOnLinux("/proc is how Linux tells.");
        Write("proc/12/cmdline", "reaper\0SteamLaunch\0AppId=5\0");
        File.CreateSymbolicLink(At("proc/12/exe"), "/games/reaper (deleted)");
        Folder("proc/13");
        Write("proc/self/cmdline", "no\0");

        var programs = new SystemPrograms(At("proc")).Current();

        var program = Assert.Single(programs);
        Assert.Equal((12, "/games/reaper"), (program.Id, program.Path));
        Assert.Equal(["reaper", "SteamLaunch", "AppId=5"], program.Arguments);
        AssertNothingLogged();
    }

    private void AssertNothingLogged() => Assert.Empty(Log.Entries);
}
