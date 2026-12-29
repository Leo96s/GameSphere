using System.Diagnostics;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Tracking;

public sealed class MinecraftRunningTests : IDisposable
{
    private const string Token = "made-up-token";
    private readonly MinecraftFiles _files = new();

    public void Dispose() => _files.Dispose();

    private RunningProgram Read(string program, string? cwd, params string[] arguments)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Reads the /proc of Linux.");
        var folder = _files.At($"proc-{Guid.NewGuid():N}/7");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "cmdline"), string.Join('\0', arguments) + "\0");
        File.CreateSymbolicLink(Path.Combine(folder, "exe"), program);
        if (cwd is not null)
        {
            Directory.CreateSymbolicLink(Path.Combine(folder, "cwd"), cwd);
        }

        return Assert.Single(new SystemPrograms(Path.GetDirectoryName(folder)!).Current());
    }

    [Fact]
    public void Of_java_only_what_tells_a_folder_is_kept()
    {
        var program = Read("/usr/lib/jvm/bin/java", "/games/here", "java", "-Xmx4G", "-Djava.library.path=/x/natives", "Main",
            "--username", "someone", "--accessToken", Token, "--gameDir", "/games/mc", "--gameDir=/games/other");

        Assert.Equal(["java", "-Djava.library.path=/x/natives", "--gameDir", "/games/mc", "--gameDir=/games/other"], program.Arguments);
        Assert.Equal("/games/here", program.WorkingFolder);
    }

    [Fact]
    public void No_program_keeps_a_token()
    {
        var program = Read("/usr/bin/sh", "/games/here", "sh", "--accessToken", Token, "-c", "run --accessToken " + Token, "end");

        Assert.Equal(["sh", "-c", "end"], program.Arguments);
        Assert.Null(program.WorkingFolder);
    }

    [Fact]
    public void Windows_reads_the_folder_of_java_and_nothing_secret()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Only Windows asks a program for its command line.");
        var java = _files.At("java.exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), java);
        var start = new ProcessStartInfo(java) { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var argument in new[] { "/k", "--gameDir", @"C:\a folder", "--accessToken", Token })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        try
        {
            var seen = new SystemPrograms().Current().Single(program => program.Id == process.Id);

            Assert.Equal(["--gameDir", @"C:\a folder"], seen.Arguments.Skip(1));
            Assert.EndsWith("java.exe", seen.Arguments[0].Trim('"'), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            process.Kill();
            process.WaitForExit();
        }
    }

    [Theory]
    [InlineData("--gameDir", "official")]
    [InlineData("--gameDir=", "official")]
    [InlineData("-Djava.library.path=", "natives")]
    [InlineData("cwd", "prism")]
    public void Java_is_Minecraft_when_it_tells_a_known_folder(string how, string which)
    {
        var (games, folders) = Game();
        var official = _files.At(".minecraft");
        var instance = _files.At(".local/share/PrismLauncher/instances/one");
        var path = which switch { "official" => official, "natives" => instance + "/natives", _ => instance + "/minecraft" };
        string[] arguments = how switch { "--gameDir" => [how, path], "cwd" => [], _ => [how + path] };
        var program = new RunningProgram(1, "/usr/bin/java", arguments) { WorkingFolder = how == "cwd" ? path : null };

        var open = new GameRecogniser().OpenGames([program, program with { Id = 2 }], games, folders);

        Assert.Equal([games[0].Id], open);
    }

    [Fact]
    public void Java_elsewhere_and_other_programs_in_its_folder_do_not_count()
    {
        var (games, folders) = Game();

        var open = new GameRecogniser().OpenGames(
            [
                new RunningProgram(1, "/usr/bin/java", ["--gameDir", _files.At("server")]),
                new RunningProgram(2, _files.At(".minecraft/runtime/bin/java"), []),
                new RunningProgram(3, _files.At(".minecraft/launcher/minecraft-launcher"), []),
            ],
            games, folders);

        Assert.Empty(open);
    }

    [Fact]
    public void A_java_game_under_Proton_is_still_known_by_its_Windows_path()
    {
        var folder = _files.At("games/Blocks of Java");
        Directory.CreateDirectory(folder);
        var game = new LocalGame(
            Guid.NewGuid(), "Blocks of Java", GameStore.Folder, folder, null, null, false, LocalGameStatus.InLibrary);
        var program = Read("/opt/proton/bin/wine64-preloader", null,
            "Z:" + folder.Replace('/', '\\') + "\\jre\\bin\\javaw.exe", "-Xmx2G", "--accessToken", Token, "-jar", "game.jar");

        Assert.Equal([program.Arguments[0]], program.Arguments);
        Assert.Equal([game.Id], new GameRecogniser().OpenGames([program], [game], _files.Folders));
    }

    private (LocalGame[], IMinecraftFolders) Game()
    {
        Directory.CreateDirectory(_files.At(".minecraft"));
        Directory.CreateDirectory(_files.At(".local/share/PrismLauncher/instances/one/minecraft"));
        var game = new LocalGame(
            Guid.NewGuid(), MinecraftSource.Title, GameStore.Minecraft, _files.At(".minecraft"), null, null, false, LocalGameStatus.Waiting);
        return ([game], _files.Folders);
    }
}
