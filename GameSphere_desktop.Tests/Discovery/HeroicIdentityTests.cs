using GameSphere_desktop.Discovery;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Discovery;

public sealed class HeroicIdentityTests : DiscoveryTest
{
    private const string Heroic = "home/.config/heroic/";

    [Fact]
    public void Each_game_of_heroic_keeps_how_heroic_knows_it()
    {
        Json(Heroic + "legendaryConfig/legendary/installed.json", new Dictionary<string, object>
        {
            ["Sugar"] = new { title = "Epic game", install_path = Folder("home/Games/e"), is_dlc = false },
        });
        Json(Heroic + "gog_store/installed.json", new { installed = new[] { new { appName = "1207", install_path = Folder("home/Games/g") } } });
        Json(Heroic + "store_cache/gog_library.json", new { games = new[] { new { app_name = "1207", title = "Gog game" } } });
        Json(Heroic + "nile_config/nile/installed.json", new[] { new { id = "amzn1", path = Folder("home/Games/a") } });
        Json(Heroic + "store_cache/nile_library.json", new { library = new[] { new { app_name = "amzn1", title = "Amazon game" } } });
        Json(Heroic + "sideload_apps/library.json", new
        {
            games = new[] { new { app_name = "hand", title = "Hand game", install = new { executable = Program("home/Games/h/run.exe") } } },
        });

        var games = Search(new HeroicSource(Log), Home).ToDictionary(game => game.Title, game => game.Heroic);

        Assert.Equal(new HeroicGame(HeroicRunner.Legendary, "Sugar"), games["Epic game"]);
        Assert.Equal(new HeroicGame(HeroicRunner.Gog, "1207"), games["Gog game"]);
        Assert.Equal(new HeroicGame(HeroicRunner.Nile, "amzn1"), games["Amazon game"]);
        Assert.Equal(new HeroicGame(HeroicRunner.Sideload, "hand"), games["Hand game"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_identity_stays_when_another_source_wins(bool isHeroicFirst)
    {
        var heroic = new FoundGame("Game", GameStore.Heroic, Folder("home/Games/e"), null, 10, false) { Heroic = new(HeroicRunner.Legendary, "Sugar") };
        var steam = new FoundGame("Game", GameStore.Steam, Folder("home/Games/s"), 42, 5, false);
        Source[] sources = [new(heroic), new(steam)];
        var finder = new GameFinder(isHeroicFirst ? sources : [.. sources.Reverse()], Log);

        var merged = Assert.Single((await finder.FindAsync([Home], null, Token)).Games);
        Assert.Equal((GameStore.Steam, heroic.Heroic), (merged.Store, merged.Heroic));
    }

    [Fact]
    public void The_identity_is_kept_in_the_state_and_a_later_search_does_not_lose_it()
    {
        var data = new DataFolder(Folder("data"));
        var found = new FoundGame("Game", GameStore.Heroic, "/pc/game", null, null, false) { Heroic = new(HeroicRunner.Legendary, "Sugar") };
        var state = new LocalState(data, Log);
        state.Merge([found]);
        state.Merge([found with { Heroic = null }]);
        state.Save();

        Assert.Equal(found.Heroic, Assert.Single(new LocalState(data, Log).Games).Heroic);
    }

    [Fact]
    public void A_later_search_gives_the_identity_to_a_game_already_known()
    {
        var state = new LocalState(new DataFolder(Folder("data")), Log);
        var found = new FoundGame("Game", GameStore.Heroic, "/pc/game", null, null, false);
        state.Merge([found]);

        state.Merge([found with { Heroic = new(HeroicRunner.Gog, "1") }]);

        Assert.Equal(new HeroicGame(HeroicRunner.Gog, "1"), Assert.Single(state.Games).Heroic);
    }

    private sealed class Source(FoundGame game) : IGameSource
    {
        public IReadOnlyList<string> LeftOut => [];

        public IEnumerable<FoundGame> Find(IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken) => [game];

        public IEnumerable<FoundGame> FindIn(SearchPlace place, IReadOnlyList<SearchPlace> places, CancellationToken cancellationToken) => [game];
    }
}
