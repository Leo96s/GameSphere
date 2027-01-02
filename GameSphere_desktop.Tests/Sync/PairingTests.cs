using System.Text.Json;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Criterion 98 and risk A5.</summary>
public sealed class PairingTests : IDisposable
{
    private const string Key = "gsd_0123456789abcdefghijklmnopqrstuvwxyzABCDEFG";
    private const string DeviceCode = "secret-device-code";
    private readonly TemporaryData _data = new();
    private readonly MemoryKeyStore _store = new();
    private readonly MemoryLog _log = new();
    private readonly List<Uri> _opened = [];
    private readonly List<PairingCode> _shown = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _data.Dispose();

    private static string Started(string code = "BCDF-GHJK", int expires = 600, int interval = 5) => JsonSerializer.Serialize(
        new { deviceCode = DeviceCode, userCode = code, expiresInSeconds = expires, intervalSeconds = interval }, TestJson.Plain);

    private static HttpResponseMessage Pending() => FakeHandler.Error(400, "pairing_pending");

    private static HttpResponseMessage Approved() => FakeHandler.Json($$"""{"token":"{{Key}}"}""");

    /// <summary>A site that answers the code and then, to each question about the key, what the test says.</summary>
    private static FakeHandler Site(Func<int, HttpResponseMessage> token, string? started = null)
    {
        var asked = 0;
        return new FakeHandler(request => request.Path switch
        {
            "/api/devices/pairings" => FakeHandler.Json(started ?? Started()),
            "/api/devices/pairings/token" => token(++asked),
            "/api/devices/current" => FakeHandler.Error(204),
            _ => FakeHandler.Error(404),
        });
    }

    private Pairing Create(
        FakeHandler site, ManualClock clock, LocalState? state = null, IKeyStore? store = null, IErrorLog? log = null, Exception? browser = null)
    {
        Assert.True(ServerAddress.TryParse("https://games.example.com", out var address));
        var key = new DeviceKey(store ?? _store, address);
        return new Pairing(
            new GameSphereApi(site, address, () => key.Current, clock), key, state ?? new LocalState(_data.Folder, _log),
            page =>
            {
                _opened.Add(page);
                return browser is null ? Task.CompletedTask : Task.FromException(browser);
            },
            clock, log ?? _log);
    }

    private static int Asked(FakeHandler site) => site.Requests.Count(request => request.Path.EndsWith("/token", StringComparison.Ordinal));

    [Fact]
    public async Task An_approved_code_links_the_pc()
    {
        var clock = new ManualClock();
        var start = clock.GetUtcNow();
        var site = Site(count => count < 3 ? Pending() : Approved());

        var outcome = await Create(site, clock).RunAsync("My PC", _shown.Add, Token);

        Assert.Equal(PairingOutcome.Linked, outcome);
        Assert.Contains(Key, _store.Saved);
        Assert.Contains("https://games.example.com", _store.Saved);
        Assert.Equal(new Uri("https://games.example.com/profile/pc#code=BCDF-GHJK"), Assert.Single(_opened));
        var shown = Assert.Single(_shown);
        Assert.Equal(("BCDF-GHJK", start + TimeSpan.FromMinutes(10)), (shown.Code, shown.ExpiresAt));
        Assert.Equal(Enumerable.Repeat(TimeSpan.FromSeconds(5), 3), clock.Waits);
        var asked = JsonDocument.Parse(site.Requests[0].Body).RootElement;
        Assert.Equal("My PC", asked.GetProperty("name").GetString());
        Assert.Equal(OperatingSystem.IsWindows() ? "windows" : "linux", asked.GetProperty("platform").GetString());
        Assert.All(site.Requests.Skip(1), request => Assert.Equal(DeviceCode, JsonDocument.Parse(request.Body).RootElement.GetProperty("deviceCode").GetString()));
        Assert.All(site.Requests, request => Assert.Null(request.Authorization));
    }

    [Fact]
    public async Task A_code_that_ends_early_is_no_longer_valid()
    {
        var site = Site(count => count < 3 ? Pending() : FakeHandler.Error(400, "pairing_expired"));

        Assert.Equal(PairingOutcome.NoLongerValid, await Create(site, new ManualClock()).RunAsync("My PC", _shown.Add, Token));
        Assert.Null(_store.Saved);
    }

    [Fact]
    public async Task A_code_that_nobody_confirms_expires_after_its_time()
    {
        var clock = new ManualClock();
        var start = clock.GetUtcNow();
        var site = Site(_ => Pending());

        Assert.Equal(PairingOutcome.Expired, await Create(site, clock).RunAsync("My PC", _shown.Add, Token));

        Assert.Equal(TimeSpan.FromMinutes(10), clock.GetUtcNow() - start);
        Assert.InRange(Asked(site), 110, 120);
    }

    [Fact]
    public async Task The_app_never_asks_for_more_than_ten_minutes()
    {
        var clock = new ManualClock();
        var start = clock.GetUtcNow();

        var outcome = await Create(Site(_ => Pending(), Started(expires: int.MaxValue)), clock).RunAsync("My PC", _shown.Add, Token);

        Assert.Equal(PairingOutcome.Expired, outcome);
        Assert.Equal(TimeSpan.FromMinutes(10), clock.GetUtcNow() - start);
    }

    [Fact]
    public async Task An_interval_of_zero_does_not_flood_the_server()
    {
        var clock = new ManualClock();

        await Create(Site(count => count < 5 ? Pending() : Approved(), Started(interval: 0)), clock).RunAsync("My PC", _shown.Add, Token);

        Assert.All(clock.Waits, wait => Assert.True(wait >= TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task An_account_with_ten_pcs_is_told_so()
    {
        var site = Site(_ => FakeHandler.Error(409, "device_limit"));

        Assert.Equal(PairingOutcome.Limited, await Create(site, new ManualClock()).RunAsync("My PC", _shown.Add, Token));
        Assert.Null(_store.Saved);
    }

    [Fact]
    public async Task A_network_failure_in_the_middle_does_not_stop_it()
    {
        var site = Site(count => count switch
        {
            1 => Pending(),
            2 => throw new HttpRequestException("No route."),
            3 => FakeHandler.Error(503),
            4 => FakeHandler.Error(429, retryAfter: "20"),
            _ => Approved(),
        });
        var clock = new ManualClock();

        Assert.Equal(PairingOutcome.Linked, await Create(site, clock).RunAsync("My PC", _shown.Add, Token));
        Assert.Equal(TimeSpan.FromSeconds(20), clock.Waits[4]);
        Assert.Single(_opened);
    }

    [Fact]
    public async Task A_network_that_never_comes_back_ends_with_the_code()
    {
        var clock = new ManualClock();
        var start = clock.GetUtcNow();

        var outcome = await Create(Site(_ => throw new HttpRequestException("No route.")), clock).RunAsync("My PC", _shown.Add, Token);

        Assert.Equal(PairingOutcome.Expired, outcome);
        Assert.Equal(TimeSpan.FromMinutes(10), clock.GetUtcNow() - start);
    }

    [Theory]
    [InlineData("")]
    [InlineData("BCDFGHJK")]
    [InlineData("bcdf-ghjk")]
    [InlineData("ABCD-EFGH")]
    [InlineData("BCDF-GHJK\n")]
    [InlineData("BCDF-GHJK&next=https://evil.example.com")]
    [InlineData("../../evil")]
    [InlineData("BCDF-GHJ1")]
    public async Task A_code_with_another_format_never_opens_the_browser(string code)
    {
        var site = Site(_ => Approved(), Started(code));

        var failure = await Assert.ThrowsAsync<ApiException>(() => Create(site, new ManualClock()).RunAsync("My PC", _shown.Add, Token));

        Assert.Equal(ApiFailure.Server, failure.Kind);
        Assert.Empty(_opened);
        Assert.Empty(_shown);
        Assert.Equal(0, Asked(site));
    }

    [Fact]
    public async Task Without_a_connection_there_is_no_code()
    {
        var site = FakeHandler.InOrder(() => throw new HttpRequestException(HttpRequestError.ConnectionError));

        var failure = await Assert.ThrowsAsync<ApiException>(() => Create(site, new ManualClock()).RunAsync("My PC", _shown.Add, Token));

        Assert.Equal(ApiFailure.Offline, failure.Kind);
        Assert.Empty(_opened);
    }

    [Fact]
    public async Task Without_a_browser_the_code_still_works()
    {
        var site = Site(_ => Approved());

        var outcome = await Create(site, new ManualClock(), browser: new InvalidOperationException("No browser.")).RunAsync("My PC", _shown.Add, Token);

        Assert.Equal(PairingOutcome.Linked, outcome);
        Assert.Single(_shown);
    }

    [Fact]
    public async Task It_can_be_stopped_while_it_waits()
    {
        var clock = new ManualClock { SkipsWaits = false };
        using var stop = new CancellationTokenSource();
        var site = Site(_ => Approved());
        var running = Create(site, clock).RunAsync("My PC", _shown.Add, stop.Token);
        await clock.FirstWait.WaitAsync(TimeSpan.FromSeconds(10), Token);

        await stop.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => running);
        Assert.Equal(0, Asked(site));
        Assert.Null(_store.Saved);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_key_that_cannot_be_kept_unlinks_the_pc(bool isOffline)
    {
        _store.OnSave = new KeyStoreException("Refused.");
        var asked = false;
        var site = new FakeHandler(request =>
        {
            if (request.Path == "/api/devices/pairings")
            {
                return FakeHandler.Json(Started());
            }

            if (request.Path == "/api/devices/pairings/token")
            {
                return Approved();
            }

            asked = request.Method == HttpMethod.Delete && request.Path == "/api/devices/current" && request.Authorization == $"Device {Key}";
            return isOffline ? throw new HttpRequestException("No route.") : FakeHandler.Error(204);
        });

        Assert.Equal(PairingOutcome.KeyNotSaved, await Create(site, new ManualClock()).RunAsync("My PC", _shown.Add, Token));

        Assert.True(asked);
        Assert.Contains(_log.Entries, entry => entry.Error is KeyStoreException);
        Assert.All(_log.Entries, entry => Assert.DoesNotContain(Key, entry.Error.ToString()));
    }

    [Fact]
    public async Task Linking_again_sends_the_library_again_but_not_what_was_refused()
    {
        var state = new LocalState(_data.Folder, _log);
        state.Merge([new FoundGame("Celeste", GameStore.Steam, "/a", 504230, null, false), new FoundGame("Demo", GameStore.Heroic, "/b", null, null, true)]);
        var library = new FakeLibrary();
        library.Known("Celeste", 5);
        var importer = library.Importer(state, _log);
        await importer.RunAsync(Token);
        await importer.ConfirmAsync([new Choice(state.Games[1].Id, ChoiceKind.Skip)], Token);
        Assert.Equal([LocalGameStatus.InLibrary, LocalGameStatus.Skipped], state.Games.Select(game => game.Status));

        await Create(Site(_ => Approved()), new ManualClock(), state).RunAsync("My PC", _shown.Add, Token);

        // Also in the file, for when the app closes right after.
        foreach (var games in new[] { state.Games, new LocalState(_data.Folder, _log).Games })
        {
            Assert.Equal([LocalGameStatus.Waiting, LocalGameStatus.Skipped], games.Select(game => game.Status));
            Assert.Null(games[0].GameId);
        }
    }

    [Fact]
    public async Task The_key_and_the_codes_are_not_in_any_other_file()
    {
        var clock = new ManualClock();
        var log = new FileErrorLog(_data.Folder, clock);
        var site = Site(count => count switch
        {
            1 => throw new HttpRequestException($"{Key} {DeviceCode}"),
            2 => FakeHandler.Json($$"""{"token":"{{Key}} "}"""),
            _ => Approved(),
        });

        await Create(site, clock, store: new FileKeyStore(_data.Folder), log: log, browser: new InvalidOperationException("BCDF-GHJK"))
            .RunAsync("My PC", _shown.Add, Token);
        log.Write("Test", new InvalidOperationException(Key));

        Assert.Contains(_data.Files, file => Path.GetFileName(file) == "app.log");
        Assert.Contains(_data.Files, file => Path.GetFileName(file) == "state.json");
        // Only the file of the key itself, which this store uses when there is no secret service.
        Assert.Equal(["device.key"], _data.FilesWith(Key));
        Assert.Empty(_data.FilesWith(DeviceCode));
        Assert.Empty(_data.FilesWith("BCDF-GHJK"));
        Assert.DoesNotContain("BCDF-GHJK", Assert.Single(_shown).ToString());
    }
}
