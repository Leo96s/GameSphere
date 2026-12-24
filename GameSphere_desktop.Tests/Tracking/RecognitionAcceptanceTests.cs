using System.Diagnostics;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Tracking;

/// <summary>Recognising the right game, also with programs that really run.</summary>
public sealed class RecognitionAcceptanceTests : DiscoveryTest
{
    private static LocalGame Game(string path, int? appId = null, bool isProgram = false, string title = "Game") =>
        new(Guid.NewGuid(), title, GameStore.Steam, path, appId, null, false, LocalGameStatus.InLibrary) { IsProgram = isProgram };

    private static IReadOnlySet<Guid> Open(RunningProgram program, params LocalGame[] games) =>
        new GameRecogniser().OpenGames([program], games);

    private static Process Start(string file, params string[] arguments)
    {
        try
        {
            return Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = false })!;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            Assert.Skip($"There is no {file} in this system.");
            throw;
        }
    }

    private static void Stop(Process process)
    {
        process.Kill(entireProcessTree: true);
        process.WaitForExit();
        process.Dispose();
    }

    [Fact]
    public void The_steam_arguments_of_a_real_process_are_read_and_recognised()
    {
        OnlyOnLinux("Arguments are only read on Linux.");
        // It ends by itself even if the test is killed.
        var process = Start("python3", "-c", "import time; time.sleep(30)", "SteamLaunch", "AppId=123", "--", "game.exe");
        try
        {
            var found = Assert.Single(new SystemPrograms().Current(), program => program.Id == process.Id);
            var game = Game("/games/other", 123);

            Assert.Contains("AppId=123", found.Arguments);
            Assert.NotNull(found.Path);
            Assert.Equal([game.Id], Open(found, game, Game("/games/twelve", 12)));
        }
        finally
        {
            Stop(process);
        }
    }

    [Fact]
    public void A_real_program_inside_the_folder_of_a_game_is_seen_through_a_link()
    {
        if (!OperatingSystem.IsLinux())
        {
            Assert.Skip("It runs a copy of a program of Linux.");
            return;
        }

        var program = Write("disk/games/Real Game/bin/sleep", "");
        File.Copy("/usr/bin/sleep", program, overwrite: true);
        File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.UserWrite);
        var link = At("disk/link");
        Directory.CreateSymbolicLink(link, At("disk/games"));
        var process = Start(Path.Combine(link, "Real Game", "bin", "sleep"), "30");
        try
        {
            var found = Assert.Single(new SystemPrograms().Current(), running => running.Id == process.Id);
            var game = Game(Path.Combine(link, "Real Game"));

            Assert.Equal([game.Id], Open(found, game, Game(Path.Combine(link, "Real"))));
        }
        finally
        {
            Stop(process);
        }
    }

    [Theory]
    [InlineData("/games/Celeste 2/Celeste")]
    [InlineData("/games/CelesteX/Celeste")]
    [InlineData("/games/Celest")]
    public void A_folder_with_a_similar_name_is_not_the_game(string program) =>
        Assert.Empty(Open(new RunningProgram(1, program, []), Game("/games/Celeste")));

    [Theory]
    [InlineData(@"Z:\games\Celeste 2\Celeste.exe")]
    [InlineData(@"D:\games\Celeste 2\Celeste.exe")]
    [InlineData(@"C:\users\steamuser\AppData\Local\thing.exe")]
    [InlineData(@"C:\windows\system32\services.exe")]
    public void A_windows_path_of_something_else_is_not_the_game(string argument) =>
        Assert.Empty(Open(new RunningProgram(1, "/proton/files/bin/wine64-preloader", [argument]), Game("/library/games/Celeste")));

    [Fact]
    public void A_shortcut_to_a_shared_program_is_never_open()
    {
        foreach (var path in new[] { "/usr/bin/wine64-preloader", "/usr/bin/python3.13", "/usr/bin/bash", "/usr/bin/flatpak" })
        {
            Assert.Empty(Open(new RunningProgram(1, path, []), Game(path, isProgram: true)));
        }
    }

    [Fact]
    public void A_steam_launch_of_an_unknown_number_is_not_taken_for_another_game() =>
        Assert.Empty(Open(new RunningProgram(1, "/steam/reaper", ["reaper", "SteamLaunch", "AppId=12", "--", "x"]), Game("/games/a", 123)));

    [Fact]
    public void An_app_id_after_the_separator_is_an_argument_of_the_game_and_not_of_steam() =>
        Assert.Empty(Open(new RunningProgram(1, "/bin/tool", ["tool", "--", "SteamLaunch", "AppId=123"]), Game("/games/a", 123)));
}
