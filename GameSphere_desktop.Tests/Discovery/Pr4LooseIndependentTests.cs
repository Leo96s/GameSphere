using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Tests.Discovery;

/// <summary>Cases taken from the plan for the games found outside the stores.</summary>
public sealed class Pr4LooseIndependentTests : DiscoveryTest
{
    private List<FoundGame> Find() => Search(new LooseGameSource(Log), Disk);

    [Fact]
    public void A_stray_program_beside_the_folders_of_the_games_does_not_hide_them()
    {
        Program("disk/Games/tool.exe");
        Program("disk/Games/Portal/portal.exe");
        Program("disk/Games/Celeste/celeste.exe");

        var titles = Titles(Find());

        Assert.Contains("Portal", titles);
        Assert.Contains("Celeste", titles);
    }

    [Fact]
    public void A_folder_that_lists_but_cannot_be_entered_does_not_stop_the_search()
    {
        OnlyOnLinux("Uses the modes of Unix.");
        // Already skipped above: this is what the analyzer of the platforms understands.
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Program("disk/Locked/Inner/game.exe");
        Program("disk/Zelda/zelda.exe");
        var locked = At("disk/Locked");
        File.SetUnixFileMode(locked, UnixFileMode.UserRead);
        try
        {
            Assert.Contains("Zelda", Titles(Find()));
        }
        finally
        {
            File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void Links_that_go_round_end_and_strange_names_do_not_stop_the_search()
    {
        OnlyOnLinux("Links without rights of administrator and names that Windows refuses.");
        Program("disk/Loop/game.exe");
        Folder("disk/Loop/a");
        Directory.CreateSymbolicLink(At("disk/Loop/a/up"), At("disk/Loop"));
        Directory.CreateSymbolicLink(At("disk/Round"), At("disk"));
        Program("disk/Games/line\nbreak/game.exe");
        Program("disk/Games/\u202e/game.exe");
        Program("disk/Games/100% [GOTY] ('é')/game.exe");

        var titles = Titles(Find());

        Assert.Contains("Loop", titles);
        Assert.Contains("100% [GOTY] ('é')", titles);
        Assert.DoesNotContain("Round", titles);
    }
}
