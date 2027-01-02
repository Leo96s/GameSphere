using GameSphere_desktop.Copies;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Localization;
using GameSphere_desktop.Notices;
using GameSphere_desktop.Records;
using GameSphere_desktop.Stores;
using GameSphere_desktop.Sync;
using GameSphere_desktop.Tests.Saves;
using GameSphere_desktop.Tests.Stores;
using GameSphere_desktop.Tests.Sync;
using GameSphere_desktop.Tests.Tracking;
using GameSphere_desktop.Tests.Views;
using GameSphere_desktop.Views;
using GameSphere_desktop.Tracking;
using GameSphere_desktop.ViewModels;

namespace GameSphere_desktop.Tests.ViewModels;

/// <summary>The whole app with a folder game and its record: PR 8A, part D. Every name is made up.</summary>
public sealed class SteamRecordWiringIndependentTests : IDisposable
{
    private const int App = 990_201;
        private readonly string _root = Directory.CreateTempSubdirectory("gs-wiring-i-").FullName;
    private readonly TemporaryData _data = new();
    private readonly FakeHeroic _heroic = new();
    private readonly List<AppSession> _sessions = [];
    private readonly List<Notice> _notices = [];

    public void Dispose()
    {
        _sessions.ForEach(session => session.Dispose());
        _heroic.Dispose();
        _data.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private sealed class Notifier(List<Notice> shown) : INotifier
    {
        public Task ShowAsync(Notice notice, CancellationToken cancellationToken)
        {
            shown.Add(notice);
            return Task.CompletedTask;
        }
    }

    private sealed record Pc(AppSession Session, MainViewModel Main, FakeServer Server, LocalState State, FakePrograms Programs,
        ManualClock Clock)
    {
        public IReadOnlyList<string> Records => [.. Server.Hours.Asked.Where(what => what.StartsWith("record "))];
    }

    private string Write(string relative, string content)
    {
        var path = Path.Combine([_root, .. relative.Split('/')]);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    private string Program(string number = "game") => Write($"{number}/run.exe", "x");

    private void Install(string numberFolder = "game", string names = "ONE")
    {
        Program();
        Write($"{numberFolder}/steam_appid.txt", $"{App}");
        Earn(names);
    }

    private void Earn(string names) => Write($"win/roaming/Vendor/{App}/achievements.ini",
        string.Concat(names.Split(',').Select(name => $"[{name}]\nAchieved=1\n")));

    private async Task<Pc> Create(bool isLinked = true, Func<string, Task>? before = null, Func<IServerLink, IServerLink>? wrap = null,
        Language language = Language.Portuguese, ServerWake? wake = null)
    {
        var log = new MemoryLog();
        var state = new LocalState(_data.Folder, log);
        var library = new FakeLibrary();
        if (state.Games.Count == 0)
        {
            library.Known("Made Up", 5);
            state.Merge([new FoundGame("Made Up", GameStore.Gog, Path.Combine(_root, "game"), null, null, false)]);
            await library.Importer(state, log).RunAsync(TestContext.Current.CancellationToken);
        }

        var server = new FakeServer(library.Importer(state, log)) { HasKey = isLinked };
        server.Site.Added = library.Owned;
        if (before is not null)
        {
            server.Hours.Before = before;
        }

        var programs = new FakePrograms();
        var clock = new ManualClock { SkipsWaits = false };
        var outbox = new Outbox(_data.Folder, log);
        // At once, from whatever thread, as the desk of the background tests does.
        var gate = new object();
        var queued = new System.Collections.Concurrent.ConcurrentQueue<Action>();
        // One at a time as on the thread of the window, without ever making a thread wait for another.
        void OnUi(Action action)
        {
            queued.Enqueue(action);
            while (!queued.IsEmpty && Monitor.TryEnter(gate))
            {
                try
                {
                    while (queued.TryDequeue(out var next))
                    {
                        next();
                    }
                }
                finally
                {
                    Monitor.Exit(gate);
                }
            }
        }

        var session = new AppSession(new AppParts
        {
            Wake = wake,
            State = state,
            Outbox = outbox,
            Programs = programs,
            Records = new RecordFolders(Path.Combine(_root, "win/public"), Path.Combine(_root, "win/roaming"), null),
            Heroic = new HeroicSession(_heroic.Home, clock, log),
            Epic = new EpicPlayTimeClient(library.Handler, clock),
            SaveFolders = new FakeSaveFolders(),
            Copies = new CopyService(_data.Folder, state,
                new MinecraftFolders(_data.Folder.Path, _data.Folder.Path, false, log), clock, log, OnUi),
            Places = new FakePlaces(TestDesk.Home),
            Find = new FakeFinder().FindAsync,
            Connect = (_, _) => wrap is null ? server : wrap(server),
            OpenBrowser = new FakeDesktop().OpenAsync,
            GetCover = (_, _) => Task.FromResult<string?>(null),
            GetIcon = (_, _) => Task.FromResult<string?>(null),
            ClearImages = () => true,
            Cache = new LibraryCache(_data.Folder, log),
            Updater = new FakeUpdater(),
            Autostart = new FakeAutostart(),
            Clock = clock,
            Log = log,
            OnUi = OnUi,
        });
        _sessions.Add(session);
        var main = new MainViewModel(session, new Texts(language), new FakeDesktop(), clock, log, OnUi, "Sala");
        NoticeBoard.Follow(session, new Texts(Language.Portuguese), clock, new Notifier(_notices), log, OnUi);
        return new Pc(session, main, server, state, programs, clock);
    }

    // Long enough for work that is in other threads to end.
    private static async Task Settle(Pc pc, int looks = 40)
    {
        for (var i = 0; i < looks; i++)
        {
            pc.Clock.Advance(TimeSpan.FromSeconds(5));
            await pc.Session.Background.TickAsync();
            await Task.Delay(15, TestContext.Current.CancellationToken);
        }
    }

    private async Task Play(Pc pc, string program)
    {
        pc.Programs.Running = [new RunningProgram(1, program, [program])];
        await Settle(pc, 30);
        Assert.Single(pc.Session.Background.Playing);
    }

    private static async Task Close(Pc pc)
    {
        pc.Programs.Running = [];
        await Settle(pc);
    }

    [Fact]
    public async Task Opening_the_app_sends_the_record_once()
    {
        Install();
        var pc = await Create();
        await pc.Main.StartAsync();
        await TestDesk.Until(() => pc.Records.Count == 1);
        await Settle(pc, 10);

        Assert.Equal($"record {pc.State.Games.Single().GameId} {App} ONE", Assert.Single(pc.Records));
    }

    [Fact]
    public async Task Closing_the_game_sends_what_changed_once_and_the_notice_waits_for_no_game()
    {
        Install(names: "ONE");
        File.Delete(Path.Combine(_root, $"win/roaming/Vendor/{App}/achievements.ini"));
        var pc = await Create();
        await pc.Main.StartAsync();
        await Play(pc, Program());
        Earn("ONE");
        Assert.Empty(pc.Records);

        await Close(pc);

        Assert.Equal($"record {pc.State.Games.Single().GameId} {App} ONE", Assert.Single(pc.Records));
        await Settle(pc, 5);
        Assert.Single(_notices);
        await Play(pc, Program());
        await Close(pc);
        Assert.Single(pc.Records);
    }

    [Fact]
    public async Task What_was_won_is_not_shown_over_an_open_game()
    {
        Install();
        var held = new TaskCompletionSource();
        var pc = await Create(before: what => what.StartsWith("record ") ? held.Task : Task.CompletedTask);
        await pc.Main.StartAsync();
        await TestDesk.Until(() => pc.Records.Count == 1);
        await Play(pc, Program());

        held.SetResult();
        await Settle(pc, 10);
        Assert.Empty(_notices);

        await Close(pc);
        await Settle(pc, 5);
        Assert.Single(_notices);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_record_that_could_not_go_follows_when_the_server_answers_or_the_app_opens_again(bool restarts)
    {
        Install();
        var isOffline = true;
        var log = new MemoryLog();
        var waking = new ManualClock { SkipsWaits = false };
        using var probes = new FakeHandler(_ => FakeHandler.Error(204));
        using var wake = new ServerWake(() => ServerAddress.Default, _ => probes, () => true, waking, log);
        Task Fails(string what) => isOffline && what.StartsWith("record ")
            ? Task.FromException(new ApiException(ApiFailure.Offline))
            : Task.CompletedTask;
        var pc = await Create(before: Fails, wake: wake);
        await pc.Main.StartAsync();
        await TestDesk.Until(() => pc.Records.Count == 1);
        await Settle(pc, 3);

        isOffline = false;
        if (restarts)
        {
            pc = await Create(before: Fails);
            await pc.Main.StartAsync();
        }
        else
        {
            // As the request that failed tells it.
            wake.Failed();
            waking.Advance(TimeSpan.FromSeconds(5));
        }

        await TestDesk.Until(() => pc.Records.Count == (restarts ? 1 : 2) && pc.State.Stores.Records.Count == 1);
    }

    [Fact]
    public async Task Without_connection_it_goes_at_the_next_close_and_nothing_is_told_before()
    {
        Install();
        var isOffline = true;
        var pc = await Create(before: what => isOffline && what.StartsWith("record ")
            ? Task.FromException(new ApiException(ApiFailure.Offline))
            : Task.CompletedTask);
        await pc.Main.StartAsync();
        await TestDesk.Until(() => pc.Records.Count == 1);
        await Settle(pc, 5);
        Assert.Empty(_notices);
        Assert.Empty(pc.State.Stores.Records);

        isOffline = false;
        await Play(pc, Program());
        await Close(pc);

        Assert.Equal(2, pc.Records.Count);
        Assert.Single(pc.State.Stores.Records);
    }

    // The number is next to the program, further in; no connection at the close and the app is closed.
    [Fact]
    public async Task A_record_that_could_not_go_is_sent_when_the_app_opens_again_also_with_the_number_in_a_subfolder()
    {
        Program();
        var program = Write("game/bin/run.exe", "x");
        Write("game/bin/steam_appid.txt", $"{App}");
        var first = await Create(before: what => what.StartsWith("record ")
            ? Task.FromException(new ApiException(ApiFailure.Offline))
            : Task.CompletedTask);
        await first.Main.StartAsync();
        await Play(first, program);
        Earn("ONE");
        await Close(first);
        Assert.NotEmpty(first.Records);
        first.Session.Dispose();

        var second = await Create();
        await second.Main.StartAsync();
        await Settle(second, 10);

        Assert.Single(second.Records);
    }

    [Fact]
    public async Task Not_linked_nothing_is_sent()
    {
        Install();
        var pc = await Create(isLinked: false);
        await pc.Main.StartAsync();
        await Settle(pc, 10);

        Assert.Empty(pc.Records);
    }

    [Fact]
    public async Task Paused_nothing_is_sent()
    {
        Install();
        var pc = await Create();
        pc.Session.Background.Pause();
        await pc.Main.StartAsync();
        await pc.Session.Records.UpdateAsync();

        Assert.Empty(pc.Records);
    }

    [Fact]
    public async Task Sending_is_work_in_progress_and_unlinking_in_the_middle_keeps_and_tells_nothing()
    {
        Install();
        var held = new TaskCompletionSource();
        var pc = await Create(before: what => what.StartsWith("record ") ? held.Task : Task.CompletedTask);
        await pc.Main.StartAsync();
        await TestDesk.Until(() => pc.Records.Count == 1);
        Assert.True(pc.Session.Busy.IsExchanging);

        await pc.Session.UnlinkAsync();
        held.SetResult();
        await Settle(pc, 10);

        Assert.Empty(pc.State.Stores.Records);
        Assert.Empty(_notices);
        Assert.False(pc.Session.Busy.IsExchanging);
    }

    [Fact]
    public async Task Closing_the_app_in_the_middle_keeps_nothing()
    {
        Install();
        var held = new TaskCompletionSource();
        var pc = await Create(before: what => what.StartsWith("record ") ? held.Task : Task.CompletedTask);
        await pc.Main.StartAsync();
        await TestDesk.Until(() => pc.Records.Count == 1);

        pc.Session.Dispose();
        held.SetResult();
        await Task.Delay(100, TestContext.Current.CancellationToken);

        Assert.Empty(pc.State.Stores.Records);
        Assert.Empty(_notices);
    }

    // E.1 and E.2 in the sheet of the app, narrow and wide.
    [Avalonia.Headless.XUnit.AvaloniaTheory]
    [InlineData(Language.Portuguese, 420)]
    [InlineData(Language.Portuguese, 1100)]
    [InlineData(Language.English, 420)]
    [InlineData(Language.English, 1100)]
    public async Task The_sheet_says_that_the_app_detected_it_and_that_the_game_is_outside_the_account(Language language, int width)
    {
        var texts = new Texts(language);
        var list = new SiteGameAchievements(1, 1,
        [
            new(4, "steam", 1, 1, AchievementDifficulty.Easy, 50, 1, AchievementState.Done, DateTimeOffset.UnixEpoch,
                new SiteSteamAchievement(new SiteText("Passos", "Steps"), new SiteText("Acaba a zona", "Finish the area"), null, 80, false), "app"),
        ], IsOutsideSteamAccount: true);
        var pc = await Create(language: language, wrap: server =>
        {
            ((FakeServer)server).Site.Games.Clear();
            ((FakeServer)server).Site.Games.Add(FakeSite.Game(1, "Invented"));
            var library = Proxy<ILibrarySite>(server.Library, "AchievementsAsync", () => Task.FromResult(list));
            return Proxy<IServerLink>(server, "get_Library", () => library);
        });
        await pc.Main.StartAsync();
        await TestDesk.Until(() => !pc.Session.Library.IsReading && pc.Main.Library.Cards.Any(card => card.Title == "Invented"));
        var card = pc.Main.Library.Cards.Single(found => found.Title == "Invented");

        pc.Main.Library.OpenCard(card);
        await TestDesk.Until(() => !pc.Session.Library.IsReadingGame);
        var sheet = pc.Main.Library.Sheet;
        sheet.Tab = GameTab.Achievements;
        using var shown = new ShownView(new GameSheetView(), pc.Main.Library, width, 2400);

        Assert.Contains(texts[TextKey.DetectedByApp], shown.Texts());
        Assert.Contains(texts[TextKey.OutsideSteamAccount], shown.Texts());
        Assert.DoesNotContain(shown.CutTexts(), cut => cut.Contains("Steam") || cut.Contains(texts[TextKey.DetectedByApp]));
    }

    private static T Proxy<T>(T real, string method, Func<object> instead)
        where T : class
    {
        var proxy = System.Reflection.DispatchProxy.Create<T, Override>();
        var made = (Override)(object)proxy;
        (made.Real, made.Method, made.Instead) = (real, method, instead);
        return proxy;
    }

    public class Override : System.Reflection.DispatchProxy
    {
        public object Real = null!;
        public string Method = "";
        public Func<object> Instead = null!;

        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Name == Method ? Instead() : targetMethod.Invoke(Real, args);
    }
}
