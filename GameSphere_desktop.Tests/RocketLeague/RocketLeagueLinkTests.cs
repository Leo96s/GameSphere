using System.Net;
using System.Net.Sockets;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.RocketLeague;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.Stores;
using GameSphere_desktop.Tests.Sync;
using Avalonia.Headless.XUnit;
using GameSphere_desktop.Tests.Tracking;
using GameSphere_desktop.Tests.Views;

namespace GameSphere_desktop.Tests.RocketLeague;

/// <summary>Turning the link on and off, with real files in temporary folders.</summary>
public sealed class RocketLeagueLinkTests : IDisposable
{
    private const string Before = "[TAGame.MatchStatsExporter_TA]\nPacketSendRate=0\nPort=5001\n";
    private readonly string _folder = Directory.CreateTempSubdirectory("rl-link-").FullName;
    private readonly LocalGame _game;
    private RocketLeagueSettings? _settings;
    private bool _crashes;

    public RocketLeagueLinkTests()
    {
        _game = new LocalGame(Guid.NewGuid(), "Rocket League", GameStore.Steam, Path.Combine(_folder, "game"), 252950, 0, false, LocalGameStatus.InLibrary);
        Directory.CreateDirectory(Path.GetDirectoryName(Ini)!);
        Directory.CreateDirectory(Path.GetDirectoryName(Own)!);
        File.WriteAllText(Ini, Before);
        File.WriteAllText(Own, Before);
    }

    public void Dispose() => Directory.Delete(_folder, true);

    private string Ini => Path.Combine(_game.Path, "TAGame", "Config", "DefaultStatsAPI.ini");

    private string Own => Path.Combine(_folder, "person", "TAGame", "Config", "TAStatsAPI.ini");

    private RocketLeagueLink Link() => new(new RocketLeagueParts(
        () => _settings,
        settings =>
        {
            // The app ends before it can write down that it is on.
            if (_crashes && settings.Enabled)
            {
                throw new IOException("crash");
            }

            _settings = settings;
            return Task.CompletedTask;
        },
        () => [_game], _ => [Path.Combine(_folder, "person")], _ => [], () => true, (_, _) => { },
        Path.Combine(_folder, "backups"), new ManualClock { SkipsWaits = false }, new MemoryLog())
    {
        // In the same call, so that the file can be looked at right after.
        Apart = work =>
        {
            work();
            return Task.CompletedTask;
        },
    });

    [Fact]
    public async Task Both_files_are_turned_on_and_go_back()
    {
        using var link = Link();

        Assert.Equal(RocketLeagueAnswer.Done, await link.EnableAsync());
        Assert.All([Ini, Own], file => Assert.Contains("PacketSendRate=1", File.ReadAllText(file)));
        Assert.Equal(RocketLeagueState.On, link.State);
        Assert.Equal(RocketLeagueAnswer.Done, await link.DisableAsync());
        Assert.All([Ini, Own], file => Assert.Equal(Before, File.ReadAllText(file)));
    }

    [Fact]
    public async Task A_read_only_file_or_a_link_changes_nothing()
    {
        using var link = Link();
        File.SetAttributes(Own, FileAttributes.ReadOnly);

        Assert.Equal(RocketLeagueAnswer.Failed, await link.EnableAsync());
        Assert.Equal(Before, File.ReadAllText(Ini));
        File.SetAttributes(Own, FileAttributes.Normal);
        File.Delete(Own);
        File.CreateSymbolicLink(Own, Ini);
        Assert.Equal(RocketLeagueAnswer.Failed, await link.EnableAsync());
        Assert.Equal(Before, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task With_the_game_open_it_is_refused_and_an_update_is_put_right_after_it_closes()
    {
        using var link = Link();
        link.Look(new HashSet<Guid> { _game.Id });
        Assert.Equal(RocketLeagueAnswer.GameRunning, await link.EnableAsync());
        link.Look(new HashSet<Guid>());
        await link.EnableAsync();
        File.WriteAllText(Ini, Before);

        link.Look(new HashSet<Guid> { _game.Id });
        link.Look(new HashSet<Guid> { _game.Id });

        Assert.Equal(RocketLeagueState.On, link.State);
        Assert.Equal(Before, File.ReadAllText(Ini));
        link.Look(new HashSet<Guid>());
        Assert.Contains("PacketSendRate=1", File.ReadAllText(Ini));
        await link.DisableAsync();
        Assert.Equal(Before, File.ReadAllText(Ini));
    }

    [Fact]
    public async Task A_turning_on_that_did_not_end_is_put_back()
    {
        _crashes = true;
        await Assert.ThrowsAsync<IOException>(() => Link().EnableAsync());
        _crashes = false;
        Assert.False(_settings!.Enabled);
        Assert.Contains("PacketSendRate=1", File.ReadAllText(Ini));

        await Link().RecoverAsync();

        Assert.All([Ini, Own], file => Assert.Equal(Before, File.ReadAllText(file)));
    }

    [Fact]
    public async Task Pause_stops_reading()
    {
        using var game = new TcpListener(IPAddress.Loopback, 0);
        game.Start();
        var port = ((IPEndPoint)game.LocalEndpoint).Port;
        File.WriteAllText(Ini, Before.Replace("5001", port.ToString()));
        File.Delete(Own);
        using var link = Link();
        await link.EnableAsync();
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        link.Look(new HashSet<Guid> { _game.Id });
        using var client = await game.AcceptTcpClientAsync(stop.Token);

        link.Pause();

        Assert.Equal(0, await client.GetStream().ReadAsync(new byte[1], stop.Token));
    }

    [Fact]
    public async Task The_waits_between_attempts_grow_up_to_a_minute()
    {
        using var closed = new TcpListener(IPAddress.Loopback, 0);
        closed.Start();
        var port = ((IPEndPoint)closed.LocalEndpoint).Port;
        closed.Stop();
        var clock = new ManualClock();
        using var stop = new CancellationTokenSource();
        var reading = StatsReader.RunAsync(port, new MatchTracker(clock), () => [], (_, _) => { }, clock, stop.Token);
        // Windows takes about two seconds to refuse each connection.
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        while (clock.Waits.Count < 7)
        {
            await Task.Delay(5, limit.Token);
        }

        await stop.CancelAsync();
        await reading;

        Assert.Equal([2, 4, 8, 16, 32, 60, 60], clock.Waits.Take(7).Select(wait => (int)wait.TotalSeconds));
    }

    [Fact]
    public void The_accounts_come_from_Heroic_also_expired_and_from_Steam()
    {
        var heroic = new FakeHeroic();
        heroic.SignIn(DateTimeOffset.UnixEpoch);
        var session = new HeroicSession(heroic.Home, TimeProvider.System, new MemoryLog());
        Assert.Equal(FakeHeroic.Account, session.AccountId());
        var home = Path.Combine(_folder, "home");
        var config = Directory.CreateDirectory(Path.Combine(home, ".local/share/Steam/config")).FullName;
        Directory.CreateDirectory(Path.Combine(home, ".local/share/Steam/steamapps"));
        File.WriteAllText(Path.Combine(config, "loginusers.vdf"), SteamFiles.LoginUsers((1, false), (2, true)));

        var accounts = new SteamSource(new MemoryLog()).AccountsInUse([new SearchPlace(home, PlaceKind.Home)], CancellationToken.None);

        Assert.StartsWith("7656", Assert.Single(accounts));
    }

    [Fact]
    public async Task A_queued_match_is_sent_once_and_a_refused_one_leaves()
    {
        using var desk = await BackgroundDesk.CreateAsync();
        var sent = new List<string>();
        var refuses = false;
        desk.Site = request =>
        {
            sent.Add(request.Path);
            return refuses
                ? FakeHandler.Error(400, "match_invalid")
                : FakeHandler.Json("""{"unlocked":[]}""");
        };
        MatchResult Match() => new(Guid.NewGuid(), DateTimeOffset.UnixEpoch, true, false, 1, 1, 0, 0, 0, 1, 100, 11, new Dictionary<string, int>());
        var match = Match();
        desk.Outbox.QueueMatch(desk.Game.Id, match);

        await desk.Work.SendAsync();
        await desk.Work.SendAsync();

        Assert.EndsWith($"/matches/{match.Key}", Assert.Single(sent));
        Assert.Empty(desk.Outbox.Matches);
        refuses = true;
        desk.Outbox.QueueMatch(desk.Game.Id, Match());
        await desk.Work.SendAsync();
        Assert.Empty(desk.Outbox.Matches);
    }
}

/// <summary>The link inside the app.</summary>
public sealed class RocketLeagueWiringTests
{
    [AvaloniaFact]
    public async Task The_game_of_the_library_is_turned_on_queued_and_put_back_on_unlink()
    {
        var (desk, folder) = await RocketLeagueScreens.OpenAsync();
        using var _ = desk;
        var link = desk.Session.RocketLeague;

        Assert.Equal(RocketLeagueAnswer.Done, await link.EnableAsync());
        Assert.True(desk.State.Settings.RocketLeague!.Enabled);
        desk.Session.Background.Queue(
            desk.State.Games.Single().Id,
            new MatchResult(Guid.NewGuid(), DateTimeOffset.UnixEpoch, true, false, 1, 1, 0, 0, 0, 1, 100, 11, new Dictionary<string, int>()));
        Assert.Equal(1, Assert.Single(desk.Session.Background.Pending).Matches);

        Assert.Null(await desk.Session.UnlinkAsync());

        Assert.Equal(RocketLeagueScreens.Ini, File.ReadAllText(RocketLeagueScreens.IniOf(folder)));
        Assert.Equal(RocketLeagueState.Off, link.State);
    }
}
