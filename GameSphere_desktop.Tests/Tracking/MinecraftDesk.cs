using System.Diagnostics;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.Saves;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Tracking;

/// <summary>The work in the background with Minecraft in a made-up home, and the real copies.</summary>
internal sealed class MinecraftDesk : IDisposable
{
    private readonly TemporaryData _data = new();
    private readonly CancellationTokenSource _linked = new();

    private MinecraftDesk()
    {
        Library.Known(MinecraftSource.Title, 5);
        Library.Before = request => request.Path.Contains("/sessions/") || request.Path.EndsWith("/saves")
            ? Site?.Invoke(request) ?? (request.Method == HttpMethod.Get ? FakeHandler.Json("[]") : BackgroundDesk.Sent())
            : null;
    }

    public static async Task<MinecraftDesk> CreateAsync()
    {
        var desk = new MinecraftDesk();
        Directory.CreateDirectory(desk.Files.At(".minecraft/saves"));
        desk.State = new LocalState(desk._data.Folder, desk.Log);
        desk.State.Merge([new FoundGame(MinecraftSource.Title, GameStore.Minecraft, desk.Files.At(".minecraft"), null, null, false)]);
        await desk.Library.Importer(desk.State, desk.Log).RunAsync(TestContext.Current.CancellationToken);
        desk.Start();
        return desk;
    }

    /// <summary>As when the app starts: reads what was left and begins to follow.</summary>
    public void Start()
    {
        // The app that ran before is gone.
        Work?.Dispose();
        State = new LocalState(_data.Folder, Log);
        Outbox = new Outbox(_data.Folder, Log);
        Assert.True(ServerAddress.TryParse("https://games.example.com", out var address));
        var key = Library.DeviceKey!;
        var sender = new OutboxSender(
            new GameSphereApi(Library.Handler, address, () => key.Current, Library.Clock), State, Outbox, key, Log);
        Copies = new CopyService(_data.Folder, State, Files.Folders, Clock, Log, action => action());
        Work = new BackgroundWork(
            Programs, new FakeSaveFolders(), Outbox, State, Clock, Log, action => action(), sender.RunAsync,
            () => { }, Files.Folders, Copies);
        Work.SessionSent += Summaries.Add;
        Work.PlayerAsked += Asked.Add;
        Work.Activate(_linked.Token);
    }

    public MinecraftFiles Files { get; } = new();

    public MemoryLog Log { get; } = new();

    public ManualClock Clock { get; } = new() { SkipsWaits = false };

    public FakeLibrary Library { get; } = new();

    public FakePrograms Programs { get; } = new();

    public LocalState State { get; private set; } = null!;

    public Outbox Outbox { get; private set; } = null!;

    public CopyService Copies { get; private set; } = null!;

    public BackgroundWork Work { get; private set; } = null!;

    public List<SessionSummary> Summaries { get; } = [];

    public List<Guid> Asked { get; } = [];

    public Func<SentRequest, HttpResponseMessage?>? Site { get; set; }

    public LocalGame Game => State.Games.Single();

    public IReadOnlyList<SentRequest> Uploads =>
        [.. Library.Handler.Requests.Where(request => request.Method == HttpMethod.Post && request.Path.Contains("/saves"))];

    /// <summary>A date after the game of the test opened.</summary>
    public DateTime Played => Clock.GetUtcNow().UtcDateTime.AddSeconds(1);

    public async Task TickAsync()
    {
        Clock.Advance(TimeSpan.FromSeconds(5));
        await Work.TickAsync();
        await Work.Registered;
    }

    public async Task OpenAsync()
    {
        Programs.Running = [new RunningProgram(1, "/usr/bin/java", ["--gameDir", Files.At(".minecraft")])];
        await TickAsync();
    }

    public async Task CloseAsync()
    {
        Programs.Running = [];
        for (var i = 0; i < 3; i++)
        {
            await TickAsync();
        }

        await IdleAsync();
    }

    public async Task IdleAsync()
    {
        var watch = Stopwatch.StartNew();
        while (Work.IsBusy || !Copies.Idle.IsCompleted)
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(20), "The work did not end.");
            Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Open for a minute and a half, with what the game writes meanwhile.</summary>
    public async Task PlayAsync(Action play)
    {
        await OpenAsync();
        play();
        for (var i = 0; i < 18; i++)
        {
            await TickAsync();
        }

        await CloseAsync();
    }

    public void Dispose()
    {
        _linked.Cancel();
        Work.Dispose();
        _linked.Dispose();
        _data.Dispose();
        Files.Dispose();
    }
}
