using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Saves;
using GameSphere_desktop.Tests.Stores;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Tracking;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>Criteria 98, 101 and 106 from end to end, with the real <see cref="ServerLink"/> and a false network and keyring.</summary>
[Collection(nameof(TestDesk))]
public sealed class WholePathTests
{
    [AvaloniaFact]
    public async Task Links_imports_is_unlinked_on_the_site_and_links_again()
    {
        using var data = new TemporaryData();
        var (log, keys, site, desktop) = (new MemoryLog(), new MemoryKeyStore(), new FakeLibrary(), new FakeDesktop());
        using var heroic = new FakeHeroic();
        var finder = new FakeFinder { Games = { TestDesk.Game("Hades") } };
        site.Known("Hades", 1);
        var isUnlinked = false;
        site.Before = request => request.Path switch
        {
            "/api/devices/pairings" => FakeHandler.Json(
                """{"deviceCode":"secret-device-code","userCode":"BCDF-GHJK","expiresInSeconds":600,"intervalSeconds":5}"""),
            "/api/devices/pairings/token" => FakeHandler.Json($$"""{"token":"{{FakeLibrary.Key}}"}"""),
            _ when isUnlinked => FakeHandler.Error(401),
            "/api/devices/current" => FakeHandler.Json("""{"id":1,"name":"Sala"}"""),
            _ => null,
        };
        var state = new LocalState(data.Folder, log);
        var outbox = new Outbox(data.Folder, log);
        var dispatcher = Avalonia.Threading.Dispatcher.UIThread;
        using var session = new AppSession(new AppParts
        {
            State = state,
            Outbox = outbox,
            Programs = new FakePrograms(),
            Heroic = new HeroicSession(heroic.Home, site.Clock, log),
            Epic = new EpicPlayTimeClient(site.Handler, site.Clock),
            SaveFolders = new FakeSaveFolders(),
            Copies = new CopyService(data.Folder, state, new MinecraftFolders(data.Folder.Path, data.Folder.Path, false, log), site.Clock, log, action => dispatcher.Post(action)),
            Places = new FakePlaces(TestDesk.Home),
            Find = finder.FindAsync,
            Connect = (address, open) => new ServerLink(address, site.Handler, keys, state, outbox, open, site.Clock, log),
            OpenBrowser = desktop.OpenAsync,
            GetCover = (_, _) => Task.FromResult<string?>(null),
            GetIcon = (_, _) => Task.FromResult<string?>(null),
            ClearImages = () => true,
            Cache = new LibraryCache(data.Folder, log),
            Updater = new FakeUpdater(),
            Autostart = new FakeAutostart(),
            Clock = new ManualClock { SkipsWaits = false },
            Log = log,
            OnUi = action => dispatcher.Post(action),
        });
        var main = new MainViewModel(
            session, new Texts(Language.Portuguese), desktop, new ManualClock { SkipsWaits = false }, log, action => action(), "Sala");

        await main.StartAsync();
        await main.Link.LinkCommand.RunAsync();
        Assert.Equal(LinkStep.Linked, main.Link.Step);
        Assert.Equal("http://localhost:8080/profile/pc#code=BCDF-GHJK", Assert.Single(desktop.Opened).ToString());
        Assert.Contains(FakeLibrary.Key, keys.Saved);
        await session.SearchAsync();
        Assert.Equal(LocalGameStatus.InLibrary, Assert.Single(state.Games).Status);

        // A reading still going would be refused first, and that stops the search.
        await TestDesk.Until(() => !session.Library.IsReading && !session.IsSending);
        isUnlinked = true;
        finder.Games.Add(TestDesk.Game("Celeste"));
        await session.SearchAsync();
        Assert.Null(keys.Saved);
        Assert.Same(main.Link, main.Screen);
        Assert.True(main.Link.IsLost);
        Assert.Equal(2, state.Games.Count);

        isUnlinked = false;
        site.Owned.Clear();
        site.Known("Celeste", 2);
        await main.Link.LinkCommand.RunAsync();
        Assert.All(state.Games, game => Assert.Equal(LocalGameStatus.Waiting, game.Status));
        main.Link.NotNowCommand.Execute(null);
        await TestDesk.Until(() => state.Games.All(game => game.Status == LocalGameStatus.InLibrary) && !session.IsSending);
        Assert.Equal(["Celeste", "Hades"], site.Owned.Keys.Order());
        Assert.Empty(data.FilesWith(FakeLibrary.Key));
        Assert.DoesNotContain(log.Entries, entry => entry.Error.ToString().Contains(FakeLibrary.Key));
    }
}
