using System.Diagnostics;
using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Tests.Discovery;

/// <summary>Drive letters, links and permissions, which depend on the system.</summary>
public sealed class DiskTests : DiscoveryTest
{
    private const string Letters = "Only Linux has to guess the disk of a drive letter.";
    private const string Links = "Links need special rights on Windows.";
    private const string Manifests = "/ProgramData/Epic/EpicGamesLauncher/Data/Manifests/a.item";
    private const string Steam = "home/.local/share/Steam";

    [Theory]
    [InlineData(new string[0], null)]
    [InlineData(new[] { "disk" }, "disk")]
    [InlineData(new[] { "second" }, "second")]
    [InlineData(new[] { "second", "third" }, null)]
    [InlineData(new[] { "disk", "second" }, "disk")]
    [InlineData(new[] { "home" }, null)]
    public void A_drive_letter_is_the_disk_that_has_the_folder(string[] disks, string? expected)
    {
        OnlyOnLinux(Letters);
        foreach (var disk in disks)
        {
            Folder(disk + "/Games/Alan");
        }

        Epic(@"D:\Games\Alan");

        var games = Search(new EpicSource(Log), Home, Disk, Place("second", PlaceKind.Disk), Place("third", PlaceKind.Disk));

        Assert.Equal(expected is null ? [] : [At(expected + "/Games/Alan")], games.Select(game => game.Path));
    }

    [Theory]
    [InlineData(@"D:\GAMES\alan")]
    [InlineData("d:/games/ALAN/")]
    public void Names_are_found_whatever_their_case(string path)
    {
        OnlyOnLinux(Letters);
        Folder("disk/Games/Alan");
        Epic(path);

        Assert.Equal(At("disk/Games/Alan"), Assert.Single(Search(new EpicSource(Log), Disk)).Path);
    }

    [Theory]
    [InlineData(@"D:\")]
    [InlineData("D:")]
    [InlineData(@"D:\..\outside")]
    [InlineData(@"\\server\share\Alan")]
    [InlineData("Games/Alan")]
    [InlineData("../outside")]
    public void Paths_that_are_not_a_folder_in_a_disk_are_refused(string path)
    {
        Folder("disk/Games/Alan");
        Folder("outside");
        Epic(path);

        Assert.Empty(Search(new EpicSource(Log), Disk));
    }

    [Fact]
    public void A_windows_steam_on_a_linux_pc_leads_to_its_libraries()
    {
        OnlyOnLinux(Letters);
        Folder("disk/Program Files (x86)/Steam/steamapps");
        Write("disk/Program Files (x86)/Steam/steamapps/libraryfolders.vdf", SteamFiles.Libraries(@"C:\Program Files (x86)\Steam", @"E:\Deep\Lib"));
        Folder("second/deep/lib/SteamApps/Common/Game");
        Write("second/deep/lib/SteamApps/appmanifest_10.acf", SteamFiles.Manifest(10, "Game", "game"));

        Assert.Equal(["Game"], Titles(Search(new SteamSource(Log), Disk, Place("second", PlaceKind.Disk))));
    }

    [Fact]
    public void Two_links_to_the_same_library_count_once()
    {
        OnlyOnLinux(Links);
        InstallSteamGame(Steam);
        Folder("home/.steam");
        Directory.CreateSymbolicLink(At("home/.steam/steam"), At(Steam));

        Assert.Single(Search(new SteamSource(Log), Home));
    }

    [Theory]
    [InlineData("home/.local/share/Steam")]
    [InlineData("home/.local/share/Steam/steamapps")]
    [InlineData("home/.local/share/Steam/steamapps/common")]
    [InlineData("home/.local/share/Steam/steamapps/common/Game")]
    [InlineData("home/.local/share/Steam/steamapps/appmanifest_10.acf")]
    public void Links_that_leave_the_disk_are_not_followed(string link)
    {
        OnlyOnLinux(Links);
        InstallSteamGame(Steam);
        Folder("outside");
        if (Directory.Exists(At(link)))
        {
            Directory.Move(At(link), At("outside/target"));
            Directory.CreateSymbolicLink(At(link), At("outside/target"));
        }
        else
        {
            File.Move(At(link), At("outside/target"));
            File.CreateSymbolicLink(At(link), At("outside/target"));
        }

        Assert.Empty(Search(new SteamSource(Log), Home));
    }

    [Fact]
    public void Links_inside_the_disk_are_followed()
    {
        OnlyOnLinux(Links);
        InstallSteamGame("home/elsewhere/Steam");
        Folder("home/.local/share");
        Directory.CreateSymbolicLink(At(Steam), "../../elsewhere/Steam");

        Assert.Single(Search(new SteamSource(Log), Home));
    }

    [Fact]
    public void Links_in_circles_do_not_stop_the_search()
    {
        OnlyOnLinux(Links);
        Folder("chosen");
        Directory.CreateSymbolicLink(At("chosen/loop"), At("chosen/loop"));
        Directory.CreateSymbolicLink(At("chosen/up"), At("chosen"));
        Directory.CreateSymbolicLink(At("chosen/gone"), At("chosen/missing"));
        Program("chosen/Game/game.exe");

        Assert.Contains("Game", Titles(Search(new FolderSource(Log), new SearchPlace(At("chosen"), PlaceKind.Folder))));
    }

    [Fact]
    public void What_cannot_be_read_is_logged_and_skipped()
    {
        OnlyOnLinux("Uses Unix permissions.");
        Assert.SkipWhen(Environment.IsPrivilegedProcess, "An administrator can read everything.");
        InstallSteamGame(Steam);
        var manifest = Write(Steam + "/steamapps/appmanifest_11.acf", SteamFiles.Manifest(11, "Hidden", "Game"));
        SetMode(manifest, UnixFileMode.None);
        var closed = Folder("chosen/Closed");
        Program("chosen/Open/game.exe");
        SetMode(closed, UnixFileMode.None);
        try
        {
            Assert.Equal(["Game"], Titles(Search(new SteamSource(Log), Home)));
            Assert.Single(Log.Entries);
            Assert.Equal(["Open"], Titles(Search(new FolderSource(Log), new SearchPlace(At("chosen"), PlaceKind.Folder))));
            Assert.True(Log.Entries.Count > 1);
        }
        finally
        {
            SetMode(closed, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact(Timeout = 10_000)]
    public async Task A_named_pipe_does_not_hang_the_search()
    {
        OnlyOnLinux("Windows folders cannot have named pipes.");
        InstallSteamGame(Steam);
        using (var process = Process.Start("mkfifo", [At(Steam + "/steamapps/appmanifest_11.acf")]))
        {
            await process.WaitForExitAsync(Token);
        }

        var games = await Task.Run(() => Search(new SteamSource(Log), Home), Token).WaitAsync(TimeSpan.FromSeconds(8), Token);

        Assert.Single(games);
    }

    [Fact]
    public void A_linux_program_counts_only_when_it_is_one()
    {
        OnlyOnLinux("Uses Unix permissions.");
        var run = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        SetMode(Write("chosen/Native/game", "\u007fELF and more"), run);
        SetMode(Write("chosen/Script/start.sh", "#!/bin/sh"), run);
        SetMode(Write("chosen/Notes/readme", "just a text"), run);
        Write("chosen/Not allowed/game", "\u007fELF and more");

        Assert.Equal(["Native", "Script"], Titles(Search(new FolderSource(Log), new SearchPlace(At("chosen"), PlaceKind.Folder))));
    }

    private static void SetMode(string path, UnixFileMode mode)
    {
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, mode);
        }
    }

    private void InstallSteamGame(string library)
    {
        Folder(library + "/steamapps/common/Game");
        Write(library + "/steamapps/appmanifest_10.acf", SteamFiles.Manifest(10, "Game", "Game"));
    }

    private void Epic(string path)
        => Json("disk" + Manifests, new { DisplayName = "Alan", AppName = "A", InstallLocation = path, AppCategories = new[] { "games" } });
}
