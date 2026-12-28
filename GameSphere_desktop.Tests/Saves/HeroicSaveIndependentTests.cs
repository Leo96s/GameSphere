using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;

namespace GameSphere_desktop.Tests.Saves;

/// <summary>Criteria 11 to 13 with links: the layouts that Wine and Proton make.</summary>
public sealed class HeroicSaveIndependentTests : DiscoveryTest
{
    private const string Heroic = "home/.config/heroic/";
    private const string Own = "home/Games/Prefixes/Farol";
    private const string NoLinks = "Creating links needs a right that Windows does not give by default.";

    [Fact]
    public void The_links_that_wine_makes_to_the_folders_of_the_person_are_not_looked_into()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), NoLinks);
        var user = Folder($"{Own}/drive_c/users/person");
        var other = Folder("home/Documents/Another Game");
        Directory.CreateSymbolicLink(At($"{Own}/drive_c/users/person/Documents"), At("home/Documents"));
        var own = Folder($"{Own}/drive_c/users/person/Saved Games/Farol de Inverno");
        Configure("Sugar", At(Own));
        var finder = new SaveFinder(Folders(), Log);

        var before = finder.Snapshot(Game, Token);
        File.WriteAllBytes(Path.Combine(other, "slot.sav"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(own, "mine.sav"), [1, 2, 3]);
        var after = finder.Snapshot(Game, Token);

        Assert.Equal([Path.Combine(own, "mine.sav")], finder.Candidates(before, after).Select(found => found.Path));
        var decision = new SaveKeeper(finder).Decide(Game, before, after);
        Assert.Equal((SaveAction.Send, Path.Combine(own, "mine.sav")), (decision.Action, decision.Path));
        Assert.Equal([new SaveFolder(user, true)], Folders().Of(Game));
    }

    [Fact]
    public void A_prefix_that_another_game_reaches_through_a_link_is_shared()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), NoLinks);
        Folder($"{Own}/drive_c/users/person/Documents/Farol de Inverno");
        Directory.CreateSymbolicLink(At("home/Games/Alias"), At(Own));
        Configure("Sugar", At(Own));
        Configure("Other", At("home/Games/Alias"));

        Assert.False(Assert.Single(Folders().Of(Game)).IsExclusive);
    }

    [Theory]
    [InlineData("home/.wine", false)]
    [InlineData("home", true)]
    public void A_link_to_a_folder_of_the_person_counts_as_that_folder(string target, bool isIgnored)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), NoLinks);
        Folder("home/.wine/drive_c/users/person/Documents/Another Game");
        Folder("home/drive_c/users/person");
        Directory.CreateSymbolicLink(At("alias"), At(target));
        Configure("Sugar", At("alias"));

        Assert.Empty(Folders().Of(Game));
        Assert.True(isIgnored || Directory.Exists(At("alias/drive_c")));
    }

    [Fact]
    public void In_a_shared_prefix_a_save_of_another_game_is_never_taken()
    {
        var other = Folder($"{Own}/drive_c/users/person/AppData/Roaming/Another Game");
        Folder($"{Own}/drive_c/users/person/AppData/Roaming/Farol de Inverno");
        Configure("Sugar", At(Own));
        Configure("Other", At(Own));
        var finder = new SaveFinder(Folders(), Log);

        var before = finder.Snapshot(Game, Token);
        File.WriteAllBytes(Path.Combine(other, "slot.sav"), [1, 2, 3]);
        var after = finder.Snapshot(Game, Token);

        Assert.Empty(finder.Candidates(before, after));
        Assert.Equal(SaveAction.Nothing, new SaveKeeper(finder).Decide(Game, before, after).Action);
    }

    private static LocalGame Game { get; } =
        new(Guid.NewGuid(), "Farol de Inverno", GameStore.Heroic, "/pc/nowhere", null, null, false, LocalGameStatus.InLibrary)
        {
            Heroic = new HeroicGame(HeroicRunner.Legendary, "Sugar"),
        };

    private void Configure(string game, string prefix) =>
        Json($"{Heroic}GamesConfig/{game}.json", new Dictionary<string, object> { [game] = new { winePrefix = prefix } });

    private SystemSaveFolders Folders() => new(new NoPlaces(), () => [], new UserFolders([], Home.Root), Log);

    private sealed class NoPlaces : IPlaces
    {
        public IReadOnlyList<SearchPlace> Current() => [];
    }
}
