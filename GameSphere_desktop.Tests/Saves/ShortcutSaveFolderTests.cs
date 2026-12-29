using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;

namespace GameSphere_desktop.Tests.Saves;

/// <summary>The prefix that Proton makes for a game added to Steam from outside.</summary>
public sealed class ShortcutSaveFolderTests : DiscoveryTest
{
    private const string Steam = "home/.local/share/Steam/";
    private const uint Id = 3_000_000_000;
    private static readonly string Prefix = $"{Steam}steamapps/compatdata/{Id}/pfx/drive_c/users/steamuser";

    [Theory]
    [InlineData("run.exe", true)]
    [InlineData("flatpak", false)]
    [InlineData("Launcher.exe", false)]
    public void The_prefix_of_the_shortcut_is_only_of_its_game(string program, bool isLookedAt)
    {
        OnlyOnLinux("Proton is only on Linux.");
        var prefix = Folder(Prefix);

        var found = Folders(Home.Root).Of(Game(At("disk/games/" + program), null));

        Assert.Equal(isLookedAt ? [new SaveFolder(prefix, true)] : [], found);
    }

    [Fact]
    public void A_game_of_steam_with_a_shortcut_looks_in_both()
    {
        OnlyOnLinux("Proton is only on Linux.");
        var own = Folder(Prefix);
        var official = Folder($"{Steam}steamapps/compatdata/620/pfx/drive_c/users/steamuser");

        var found = Folders(Home.Root).Of(Game(At("disk/games/run.exe"), 620));

        Assert.Equal([official, own], found.Select(folder => folder.Path));
    }

    [Fact]
    public void A_save_with_a_name_of_windows_in_the_prefix_is_found()
    {
        OnlyOnLinux("Proton is only on Linux.");
        var finder = new SaveFinder(Folders(Home.Root), Log);
        var game = Game(At("disk/games/run.exe"), null);
        Folder(Prefix);
        var before = finder.Snapshot(game, Token);

        var save = Write(Prefix + "/AppData/Roaming/Rocket/SGTA50000", "data");

        Assert.Equal(save, Assert.Single(finder.Candidates(before, finder.Snapshot(game, Token))).Path);
    }

    [Fact]
    public void On_windows_the_prefix_is_not_looked_at()
    {
        Folder(Prefix);

        // Windows has no home folder of its own for these.
        Assert.Empty(Folders(home: null).Of(Game(At("disk/games/run.exe"), null)));
    }

    private static LocalGame Game(string program, int? steamAppId) =>
        new(Guid.NewGuid(), "Rocket", GameStore.Steam, program, steamAppId, null, false, LocalGameStatus.InLibrary)
        {
            IsProgram = true,
            Shortcut = new SteamShortcut(Id, program),
        };

    private SystemSaveFolders Folders(string? home) => new(new OnlyHome(Home), () => [], new UserFolders([], home), Log);

    private sealed class OnlyHome(SearchPlace home) : IPlaces
    {
        public IReadOnlyList<SearchPlace> Current() => [home];
    }
}
