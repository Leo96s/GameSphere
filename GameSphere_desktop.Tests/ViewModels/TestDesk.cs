using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Threading;
using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Discovery;
using GameSphere_desktop.Tests.Saves;
using GameSphere_desktop.Tests.Stores;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Tracking;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>The app put together with nothing real: no disks, no keyring, no browser, no network and no real clock.</summary>
internal sealed class TestDesk : IDisposable
{
    public static readonly SearchPlace Home = new("/pc/home", PlaceKind.Home);
    public static readonly SearchPlace Disk = new("/pc/disk", PlaceKind.Disk);
    public static readonly SearchPlace NewDisk = new("/pc/new", PlaceKind.Disk);
    private readonly bool _ownsData;
    // That of this test. Work that ends late and asks for the current one, while the next test makes its own, would tie it
    // to the wrong thread.
    private readonly Dispatcher _dispatcher = Dispatcher.UIThread;

    public TestDesk(TemporaryData? data = null, Texts? texts = null, bool isLinked = true, Action<LocalState>? prepare = null,
        MinecraftFiles? minecraft = null, bool wakes = false)
    {
        Minecraft = minecraft ?? new MinecraftFiles();
        (Data, _ownsData) = (data ?? new TemporaryData(), data is null);
        State = new LocalState(Data.Folder, Log);
        EpicHandler = new FakeHandler(_ => EpicAnswer());
        prepare?.Invoke(State);
        Texts = texts ?? new Texts(Language.Portuguese);
        Outbox = new Outbox(Data.Folder, Log);
        Server = new FakeServer(Library.Importer(State, Log)) { HasKey = isLinked };
        Server.Site.Added = Library.Owned;
        Probes = new FakeHandler(_ => FakeHandler.Error(ServerStatus));
        Wake = wakes ? new ServerWake(() => ServerAddress.Default, _ => Probes, () => true, Clock, Log) : null;
        Session = new AppSession(new AppParts
        {
            Wake = Wake,
            State = State,
            Outbox = Outbox,
            Programs = Programs,
            Heroic = new HeroicSession(Heroic.Home, Clock, Log),
            Epic = new EpicPlayTimeClient(EpicHandler, Clock),
            SaveFolders = new FakeSaveFolders(),
            Minecraft = Minecraft.Folders,
            Copies = new CopyService(
                Data.Folder, State, Minecraft.Folders, Clock, Log, OnUi, FreeSpace, Data.Folder.FilePath("temporary")),
            Places = Places,
            Find = Finder.FindAsync,
            Connect = (address, openBrowser) =>
            {
                Connected.Add(address);
                Server.OpenBrowser = openBrowser;
                return Server;
            },
            OpenBrowser = Desktop.OpenAsync,
            GetCover = (address, _) =>
            {
                CoversAsked.Add(address);
                return Task.FromResult(CoverFile);
            },
            GetIcon = (address, _) =>
            {
                Icons.Add(address);
                return Task.FromResult<string?>(null);
            },
            ClearImages = () =>
            {
                ClearedImages++;
                return true;
            },
            Cache = new LibraryCache(Data.Folder, Log),
            Updater = Updater,
            Autostart = Autostart,
            RestartArguments = ["--data", Data.Folder.Path],
            Clock = Clock,
            Log = Log,
            OnUi = OnUi,
        });
        Main = new MainViewModel(Session, Texts, Desktop, Clock, Log, OnUi, "Sala");
    }

    /// <summary>Null unless the test asks for it.</summary>
    public ServerWake? Wake { get; }

    /// <summary>The warm-up requests, and what they are answered.</summary>
    public FakeHandler Probes { get; }

    public int ServerStatus { get; set; } = 503;

    public FakeUpdater Updater { get; } = new();

    public FakeAutostart Autostart { get; } = new();

    /// <summary>An empty home folder, until a test puts a Heroic in it.</summary>
    public FakeHeroic Heroic { get; } = new();

    /// <summary>What Epic answers, as a list of games and seconds.</summary>
    public Func<HttpResponseMessage> EpicAnswer { get; set; } = () => FakeHandler.Json("[]");

    public FakeHandler EpicHandler { get; }

    /// <summary>The file given for every cover, when there is one.</summary>
    public string? CoverFile { get; set; }

    /// <summary>The covers asked for, from any thread.</summary>
    public ConcurrentBag<string> CoversAsked { get; } = [];

    public TemporaryData Data { get; }

    /// <summary>A home folder of its own, empty until a test puts worlds in it.</summary>
    public MinecraftFiles Minecraft { get; }

    /// <summary>What the disk of the copies says it has free.</summary>
    public long CopySpace { get; set; } = long.MaxValue;

    /// <summary>Reset to hold a copy at its start, in the middle of being made or saved elsewhere.</summary>
    public ManualResetEventSlim CopyDisk { get; } = new(true);

    public MemoryLog Log { get; } = new();

    /// <summary>Only moves when the test says so.</summary>
    public ManualClock Clock { get; } = new() { SkipsWaits = false };

    public LocalState State { get; }

    public Outbox Outbox { get; }

    public FakePrograms Programs { get; } = new();

    /// <summary>The site: what it recognises, what it has and how it fails.</summary>
    public FakeLibrary Library { get; } = new();

    public FakeServer Server { get; }

    public FakeDesktop Desktop { get; } = new();

    public FakePlaces Places { get; } = new(Home, Disk);

    public FakeFinder Finder { get; } = new();

    public List<ServerAddress> Connected { get; } = [];

    /// <summary>The icons that were asked for.</summary>
    public List<string> Icons { get; } = [];

    public int ClearedImages { get; private set; }

    public Texts Texts { get; }

    public AppSession Session { get; }

    public MainViewModel Main { get; }

    public LinkViewModel Link => Main.Link;

    public DoubtsViewModel Doubts => Main.Library.Doubts;

    public static FoundGame Game(string title, int? minutes = 90, GameStore store = GameStore.Steam, bool asks = false) =>
        new(title, store, $"/pc/home/games/{title}", null, minutes, asks);

    public static HttpResponseMessage Offline() => throw new HttpRequestException("No connection.");

    /// <summary>Waits for work in other threads. The limit is only there so that a broken app does not hang the tests.</summary>
    public static async Task Until(Func<bool> condition, [CallerArgumentExpression(nameof(condition))] string what = "")
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"Did not happen: {what}");
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
    }

    /// <summary>Recognised with no doubt, and found by the search.</summary>
    public TestDesk With(params FoundGame[] games)
    {
        foreach (var game in games)
        {
            Library.Known(game.Title, 100 + Finder.Games.Count);
            Finder.Games.Add(game);
        }

        return this;
    }

    /// <summary>Found by the search, and with an answer of the site that leaves a doubt.</summary>
    public TestDesk WithDoubt(string title, params CatalogMatch[] candidates)
    {
        Library.Doubtful(title, candidates);
        Finder.Games.Add(Game(title));
        return this;
    }

    public TestDesk WithTwoNamed(string title, int firstYear, int secondYear) => WithDoubt(
        title, FakeLibrary.Entry(firstYear, title, firstYear), FakeLibrary.Entry(secondYear, title, secondYear));

    /// <summary>Opens the app and lets the first check and sending end.</summary>
    public async Task<TestDesk> StartAsync()
    {
        await Main.StartAsync();
        if (Session.IsLinked)
        {
            await Until(() => Server.Checks > 0 && !Session.IsSending);
        }

        return this;
    }

    /// <summary>Links, and searches for the first time.</summary>
    public async Task<TestDesk> ImportAsync()
    {
        Server.HasKey = false;
        await Main.StartAsync();
        await Link.LinkCommand.RunAsync();
        Link.FindGamesCommand.Execute(null);
        await Until(() => Finder.Calls.Count > 0 && Session.Work == SessionWork.None);
        return this;
    }

    /// <summary>Moves the clock to the next look at the disks, once the app is waiting for it.</summary>
    public async Task NextDiskWatchAsync()
    {
        var looks = Places.Looks;
        await Until(() => Clock.Waits.Contains(TimeSpan.FromSeconds(15)));
        // The watch can still be on its way to the next wait.
        for (var i = 0; i < 200 && Places.Looks == looks; i++)
        {
            Clock.Advance(TimeSpan.FromSeconds(15));
            await Task.Delay(5, TestContext.Current.CancellationToken);
        }

        await Until(() => Places.Looks > looks);
    }

    public LocalGame Kept(string title) => Assert.Single(State.Games, game => game.Title == title);

    public DoubtViewModel Doubt(string title) => Assert.Single(Doubts.Items, item => item.Title == title);

    public void Dispose()
    {
        CopyDisk.Set();
        Main.Updates.Dispose();
        Session.Dispose();
        Main.Announcer.Dispose();
        Heroic.Dispose();
        // A test can dispose the desk and its window.
        if (Directory.Exists(Minecraft.Home))
        {
            Minecraft.Dispose();
        }
        if (_ownsData)
        {
            Data.Dispose();
        }
    }

    // Asked before each copy is written, outside the thread of the window.
    private long FreeSpace(string folder)
    {
        CopyDisk.Wait(TimeSpan.FromSeconds(10));
        return CopySpace;
    }

    private void OnUi(Action action)
    {
        if (_dispatcher.CheckAccess())
        {
            action();
        }
        else
        {
            _dispatcher.Post(action);
        }
    }
}

/// <summary>The site of one address. The library is the real importer against <see cref="FakeLibrary"/>.</summary>
internal sealed class FakeServer(LibraryImporter importer) : IServerLink
{
    public static readonly PairingCode Code = new(
        "BTKZ-LMRD", new Uri("http://localhost:8080/profile/pc#code=BTKZ-LMRD"), new DateTimeOffset(2026, 12, 23, 10, 10, 0, TimeSpan.Zero));

    public bool HasKey { get; set; }

    public FakeSite Site { get; } = new();

    /// <summary>In place of <see cref="Site"/>, for a test that needs the real requests.</summary>
    public ILibrarySite? OtherLibrary { get; set; }

    public ILibrarySite Library => OtherLibrary ?? Site;

    private FakeEditSite? _edit;

    public FakeEditSite Changes => _edit ??= new(Site);

    public IEditSite Edit => Changes;

    private FakeAccountSite? _account;

    public FakeAccountSite Others => _account ??= new(Site);

    public IAccountSite Account => Others;

    public FakeStoreSite Hours { get; } = new();

    public IStoreSite Stores => Hours;

    public Exception? OnLoadKey { get; set; }

    public Exception? OnCheck { get; set; }

    public Exception? OnUnlink { get; set; }

    public Exception? OnForgetKey { get; set; }

    /// <summary>What linking does after the code is on the screen.</summary>
    public Func<CancellationToken, Task<PairingOutcome>> Pair { get; set; } = _ => Task.FromResult(PairingOutcome.Linked);

    /// <summary>What asking for the code does.</summary>
    public Func<CancellationToken, Task> AskCode { get; set; } = _ => Task.CompletedTask;

    public Func<Uri, Task>? OpenBrowser { get; set; }

    public List<string> PcNames { get; } = [];

    public List<IReadOnlyList<Choice>> Confirmed { get; } = [];

    public int Checks { get; private set; }

    public int Unlinks { get; private set; }

    public int ForgottenKeys { get; private set; }

    public Task<bool> LoadKeyAsync() => OnLoadKey is null ? Task.FromResult(HasKey) : Task.FromException<bool>(OnLoadKey);

    public async Task<PairingOutcome> PairAsync(string pcName, Action<PairingCode> show, CancellationToken cancellationToken)
    {
        PcNames.Add(pcName);
        await AskCode(cancellationToken);
        show(Code);
        try
        {
            await OpenBrowser!(Code.Page);
        }
        catch (IOException)
        {
            // As in the real one, the code can be typed by hand.
        }

        return await Pair(cancellationToken);
    }

    public Task CheckAsync(CancellationToken cancellationToken)
    {
        Checks++;
        return OnCheck is null ? Task.CompletedTask : Task.FromException(OnCheck);
    }

    public Task<ImportSummary> ImportAsync(CancellationToken cancellationToken) => importer.RunAsync(cancellationToken);

    public Task<ImportSummary> ConfirmAsync(IReadOnlyList<Choice> choices, CancellationToken cancellationToken)
    {
        Confirmed.Add(choices);
        return importer.ConfirmAsync(choices, cancellationToken);
    }

    /// <summary>Holds the unlinking in its middle.</summary>
    public TaskCompletionSource? Unlinking { get; set; }

    public Task UnlinkAsync(CancellationToken cancellationToken)
    {
        Unlinks++;
        return Unlinking?.Task ?? (OnUnlink is null ? Task.CompletedTask : Task.FromException(OnUnlink));
    }

    public int QueueRounds { get; private set; }

    /// <summary>What a round of the queue does.</summary>
    public Func<Task<SendSummary>> Send { get; set; } = () => Task.FromResult(new SendSummary());

    public Task<SendSummary> SendQueueAsync(CancellationToken cancellationToken)
    {
        QueueRounds++;
        return Send();
    }

    public Task ForgetKeyAsync()
    {
        ForgottenKeys++;
        return OnForgetKey is null ? Task.CompletedTask : Task.FromException(OnForgetKey);
    }

    public void Dispose()
    {
    }
}

internal sealed class FakeDesktop : IDesktop
{
    public List<Uri> Opened { get; } = [];

    public List<string> Copied { get; } = [];

    public bool HasNoBrowser { get; set; }

    public string? Folder { get; set; }

    public int Hidden { get; private set; }

    public int Minimised { get; private set; }

    public Task OpenAsync(Uri page)
    {
        if (HasNoBrowser)
        {
            return Task.FromException(new IOException("No browser."));
        }

        Opened.Add(page);
        return Task.CompletedTask;
    }

    public Task CopyAsync(string text)
    {
        Copied.Add(text);
        return Task.CompletedTask;
    }

    public Task<string?> PickFolderAsync(string title) => Task.FromResult(Folder);

    public List<string> OpenedFolders { get; } = [];

    public bool HasNoFileManager { get; set; }

    public Task OpenFolderAsync(string path)
    {
        if (HasNoFileManager)
        {
            return Task.FromException(new IOException("No file manager."));
        }

        OpenedFolders.Add(path);
        return Task.CompletedTask;
    }

    public string? File { get; set; }

    public Task<string?> PickFileAsync(string title) => Task.FromResult(File);

    public string? Destination { get; set; }

    public List<string> Suggested { get; } = [];

    public Task<string?> SaveFileAsync(string title, string suggestedName)
    {
        Suggested.Add(suggestedName);
        return Choosing?.Task ?? Task.FromResult(Destination);
    }

    public void HideWindow() => Hidden++;

    public void MinimiseWindow() => Minimised++;

    public bool IsWindowHidden { get; set; }

    public int Quits { get; private set; }

    /// <summary>Times the app put its window in front.</summary>
    public int Shown { get; private set; }

    public void ShowWindow() => Shown++;

    /// <summary>Holds the choice of where to keep a file, as while the person is still choosing.</summary>
    public TaskCompletionSource<string?>? Choosing { get; set; }

    /// <summary>What closing the app does, before it is counted.</summary>
    public Action? OnQuit { get; set; }

    public void Quit()
    {
        OnQuit?.Invoke();
        Quits++;
    }
}

internal sealed class FakePlaces(params SearchPlace[] places) : IPlaces
{
    private volatile IReadOnlyList<SearchPlace> _connected = places;
    private int _looks;

    public IReadOnlyList<SearchPlace> Connected
    {
        get => _connected;
        set => _connected = value;
    }

    public int Looks => _looks;

    public IReadOnlyList<SearchPlace> Current()
    {
        Interlocked.Increment(ref _looks);
        return _connected;
    }
}

internal sealed class FakeFinder
{
    private TaskCompletionSource? _gate;

    public List<FoundGame> Games { get; } = [];

    public List<string> LeftOut { get; } = [];

    /// <summary>The places of each search.</summary>
    public List<IReadOnlyList<SearchPlace>> Calls { get; } = [];

    public IProgress<SearchProgress>? Progress { get; private set; }

    /// <summary>The next searches only end with <see cref="Finish"/>.</summary>
    public void Hold() => _gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public void Finish()
    {
        var gate = _gate;
        _gate = null;
        gate!.SetResult();
    }

    public async Task<SearchResult> FindAsync(
        IReadOnlyList<SearchPlace> places, IProgress<SearchProgress>? progress, CancellationToken cancellationToken)
    {
        Calls.Add(places);
        Progress = progress;
        if (_gate is { } gate)
        {
            await gate.Task.WaitAsync(cancellationToken);
        }

        return new SearchResult([.. Games], [.. LeftOut]);
    }
}
