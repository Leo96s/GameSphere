using System.Diagnostics;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Saves;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Saves;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tracking;

namespace GameSphere_desktop.Tests.Tracking;

internal sealed class FakePrograms : IRunningPrograms
{
    public volatile IReadOnlyList<RunningProgram> Running = [];

    private int _looks;

    /// <summary>How many times they were asked for.</summary>
    public int Looks => Volatile.Read(ref _looks);

    public IReadOnlyList<RunningProgram> Current()
    {
        Interlocked.Increment(ref _looks);
        return Running;
    }
}

/// <summary>The work in the background with false programs, folders, site and clock.</summary>
internal sealed class BackgroundDesk : IDisposable
{
    public const int AppId = 504230;
    private readonly TemporaryData _data = new();
    private readonly TemporaryData _saves = new();
    private CancellationTokenSource _linked = new();

    private BackgroundDesk()
    {
        Library.Known("Celeste", 5);
        Folders.Folders.Add(new SaveFolder(SavePath(""), true));
        Library.Before = Answer;
    }

    public static async Task<BackgroundDesk> CreateAsync()
    {
        var desk = new BackgroundDesk();
        var state = new LocalState(desk.Data.Folder, desk.Log);
        state.Merge([new FoundGame("Celeste", GameStore.Steam, "/games/celeste", AppId, null, false)]);
        await desk.Library.Importer(state, desk.Log).RunAsync(TestContext.Current.CancellationToken);
        desk.Start();
        return desk;
    }

    public TemporaryData Data => _data;

    public MemoryLog Log { get; } = new();

    public ManualClock Clock { get; } = new() { SkipsWaits = false };

    public FakeLibrary Library { get; } = new();

    public FakePrograms Programs { get; } = new();

    public FakeSaveFolders Folders { get; } = new();

    public LocalState State { get; private set; } = null!;

    public Outbox Outbox { get; private set; } = null!;

    public BackgroundWork Work { get; private set; } = null!;

    public CopyService Copies { get; private set; } = null!;

    /// <summary>Used from the next <see cref="Start"/>.</summary>
    public Action<string, byte[]>? WriteCopy { get; set; }

    public List<SessionSummary> Summaries { get; } = [];

    public List<Guid> Asked { get; } = [];

    public int Lost { get; private set; }

    /// <summary>What the site does with a session or a save, when it is not the usual.</summary>
    public Func<SentRequest, HttpResponseMessage?>? Site { get; set; }

    public LocalGame Game => State.Games.Single();

    public IReadOnlyList<SentRequest> Sessions => Requests(HttpMethod.Put, "/sessions/");

    public IReadOnlyList<SentRequest> Uploads => Requests(HttpMethod.Post, "/saves");

    // The temporary folder of the system can be behind a link, and the app gives real paths.
    private string RealFolder => new DirectoryInfo(_saves.Folder.Path).ResolveLinkTarget(true)?.FullName ?? _saves.Folder.Path;

    public string SavePath(string name) => Path.Combine(RealFolder, name);

    public void WriteSave(string name, string content) => File.WriteAllText(SavePath(name), content);

    /// <summary>Makes a save bigger than the site takes, without writing its bytes.</summary>
    public void Enlarge(string name)
    {
        using var file = new FileStream(SavePath(name), FileMode.OpenOrCreate, FileAccess.Write);
        file.SetLength(SaveRules.MaxBytes + 1);
    }

    /// <summary>As when the app starts: reads what was left and begins to follow.</summary>
    public void Start()
    {
        // The app that ran before is gone.
        Work?.Dispose();
        _linked.Cancel();
        _linked = new CancellationTokenSource();
        State = new LocalState(Data.Folder, Log);
        Outbox = new Outbox(Data.Folder, Log, WriteCopy);
        Assert.True(ServerAddress.TryParse("https://games.example.com", out var address));
        var key = Library.DeviceKey!;
        var sender = new OutboxSender(
            new GameSphereApi(Library.Handler, address, () => key.Current, Library.Clock), State, Outbox, key, Log);
        var minecraft = new MinecraftFolders(RealFolder, RealFolder, isWindows: false, Log);
        Copies = new CopyService(
            Data.Folder, State, minecraft, Clock, Log, action => action(), _ => long.MaxValue, Data.Folder.FilePath("temporary"));
        Work = new BackgroundWork(
            Programs, Folders, Outbox, State, Clock, Log, action => action(), sender.RunAsync, () => Lost++, copies: Copies);
        Work.SessionSent += Summaries.Add;
        Work.QuestionAsked += Asked.Add;
        Work.Activate(_linked.Token);
    }

    public async Task TickAsync(int seconds = 5)
    {
        Clock.Advance(TimeSpan.FromSeconds(seconds));
        await Work.TickAsync();
        // The files of a game that just opened are read apart.
        await Work.Registered;
    }

    public async Task OpenAsync()
    {
        Programs.Running = [new RunningProgram(1, "/steam/reaper", ["reaper", "SteamLaunch", $"AppId={AppId}"])];
        await TickAsync();
    }

    public async Task PlayAsync(int seconds)
    {
        for (var i = 0; i < seconds; i += 5)
        {
            await TickAsync();
        }
    }

    public async Task CloseAsync()
    {
        Programs.Running = [];
        await PlayAsync(15);
        await IdleAsync();
    }

    /// <summary>Moves the clock until nothing is being read or sent.</summary>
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

    public static HttpResponseMessage Sent(params (int Id, int Xp)[] unlocked) => FakeHandler.Json(
        $$"""{"unlocked":[{{string.Join(',', unlocked.Select(found => $$"""{"id":{{found.Id}},"xp":{{found.Xp}}}"""))}}]}""");

    public void Dispose()
    {
        _linked.Cancel();
        _linked.Dispose();
        _data.Dispose();
        _saves.Dispose();
    }

    private IReadOnlyList<SentRequest> Requests(HttpMethod method, string part) =>
        [.. Library.Handler.Requests.Where(request => request.Method == method && request.Path.Contains(part))];

    private HttpResponseMessage? Answer(SentRequest request) =>
        request.Path.Contains("/sessions/") || request.Path.Contains("/matches/") || request.Path.EndsWith("/saves")
            ? Site?.Invoke(request) ?? (request.Method == HttpMethod.Get ? FakeHandler.Json("[]") : Sent())
            : null;
}
