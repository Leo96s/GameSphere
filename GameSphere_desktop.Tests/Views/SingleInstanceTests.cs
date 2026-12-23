using System.IO.Pipes;
using System.Reflection;
using System.Text;
using GameSphere_desktop.Tests.Sync;

namespace GameSphere_desktop.Tests.Views;

/// <summary>Criterion 107 and risk A8: one app for each person and data folder.</summary>
public sealed class SingleInstanceTests : IDisposable
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    // Neither is public, and the app gives the tests no other way in.
    private static readonly Type Instance = typeof(App).Assembly.GetType("GameSphere_desktop.SingleInstance", throwOnError: true)!;
    private static readonly Type Options = typeof(App).Assembly.GetType("GameSphere_desktop.StartOptions", throwOnError: true)!;
    private static readonly Func<string, IDisposable?> TryTake = Instance.GetMethod("TryTake", Any)!.CreateDelegate<Func<string, IDisposable?>>();
    private static readonly Func<string, bool> AskToShow = Instance.GetMethod("AskToShow", Any)!.CreateDelegate<Func<string, bool>>();
    private readonly string _name = "GameSphere-test-" + Guid.NewGuid().ToString("N");
    private readonly MemoryLog _log = new();
    private readonly SemaphoreSlim _shown = new(0);
    private readonly List<OpenApp> _open = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _open.ForEach(app => app.Dispose());
        _shown.Dispose();
    }

    private OpenApp Open(string name)
    {
        var app = new OpenApp(name);
        _open.Add(app);
        return app;
    }

    private OpenApp OpenAndListen()
    {
        var app = Open(_name);
        app.Listen(() => _shown.Release(), _log);
        return app;
    }

    private static string NameFor(params string[] arguments) =>
        (string)Options.GetProperty("InstanceName", Any)!.GetValue(Options.GetMethod("Read", Any)!.Invoke(null, [arguments]))!;

    private async Task SendAsync(string text)
    {
        await using var pipe = new NamedPipeClientStream(".", _name, PipeDirection.Out, PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
        await pipe.ConnectAsync(Limit, Token);
        try
        {
            await pipe.WriteAsync(Encoding.UTF8.GetBytes(text), Token).AsTask().WaitAsync(Limit, Token);
        }
        catch (IOException)
        {
            // The app hung up before the end, which is its right.
        }
    }

    private async Task AssertNotShownButStillListeningAsync()
    {
        Assert.False(await _shown.WaitAsync(TimeSpan.FromMilliseconds(300), Token), "The window was shown.");
        Assert.Empty(_log.Entries.Select(entry => entry.Error.ToString()));
        await SendAsync("show\n");
        Assert.True(await _shown.WaitAsync(Limit, Token), "It no longer listens.");
    }

    [Fact]
    public void A_second_one_is_refused_until_the_first_closes()
    {
        var first = Open(_name);
        Assert.True(first.IsTaken);
        Assert.False(Open(_name).IsTaken);

        first.Dispose();

        Assert.True(Open(_name).IsTaken);
    }

    [Fact]
    public async Task The_second_one_makes_the_first_show_its_window()
    {
        OpenAndListen();

        Assert.True(await Task.Run(() => AskToShow(_name), Token));
        Assert.True(await _shown.WaitAsync(Limit, Token));
        Assert.True(await Task.Run(() => AskToShow(_name), Token));
        Assert.True(await _shown.WaitAsync(Limit, Token));
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task Every_request_in_a_row_shows_the_window()
    {
        OpenAndListen();

        for (var request = 0; request < 200; request++)
        {
            Assert.True(await Task.Run(() => AskToShow(_name), Token), $"Request {request} had no answer.");
            // The answer only comes after the window was shown.
            Assert.True(_shown.Wait(0, Token), $"Request {request} was lost.");
        }

        Assert.Empty(_log.Entries);
    }

    [Theory]
    [InlineData("")]
    [InlineData("sho")]
    [InlineData("show")]
    [InlineData("SHOW")]
    [InlineData("quit")]
    [InlineData("shower")]
    [InlineData("show /etc/passwd")]
    public async Task Any_other_word_is_ignored(string word)
    {
        OpenAndListen();

        await SendAsync(word);

        await AssertNotShownButStillListeningAsync();
    }

    [Fact]
    public async Task A_lot_of_text_is_ignored_and_the_channel_goes_on()
    {
        OpenAndListen();

        await SendAsync(new string('x', 1024 * 1024));

        await AssertNotShownButStillListeningAsync();
    }

    [Fact]
    public void Different_data_folders_do_not_mix()
    {
        var one = Path.Combine(Path.GetTempPath(), "gamesphere-one");
        var names = new[] { NameFor(), NameFor("--data", one), NameFor("--data", one + "2") };

        Assert.Equal(3, names.Distinct().Count());
        Assert.All(names, name => Assert.DoesNotContain("one", name));
        // Only the names of made-up folders are taken, never that of the real app.
        Assert.True(Open(names[1] + _name).IsTaken);
        Assert.True(Open(names[2] + _name).IsTaken);
    }

    [Theory]
    [InlineData("{0}/gamesphere-one")]
    [InlineData("{0}/other/../gamesphere-one")]
    [InlineData("{0}/gamesphere-one/")]
    public void The_same_folder_written_in_another_way_is_the_same_app(string written)
    {
        var parent = Path.TrimEndingDirectorySeparator(Path.GetTempPath());

        Assert.Equal(NameFor("--data", Path.Combine(parent, "gamesphere-one")), NameFor("--data", string.Format(null, written, parent)));
    }

    /// <summary>The place of an open app, in a thread of its own because the system gives it to a thread.</summary>
    private sealed class OpenApp : IDisposable
    {
        private readonly ManualResetEventSlim _closing = new();
        private readonly Thread _thread;
        private IDisposable? _instance;

        public OpenApp(string name)
        {
            using var ready = new ManualResetEventSlim();
            _thread = new Thread(() =>
            {
                _instance = TryTake(name);
                IsTaken = _instance is not null;
                ready.Set();
                _closing.Wait();
                _instance?.Dispose();
            }) { IsBackground = true };
            _thread.Start();
            Assert.True(ready.Wait(Limit, Token));
        }

        public bool IsTaken { get; private set; }

        public void Listen(Action show, IErrorLog log) =>
            Instance.GetMethod("Listen", Any)!.CreateDelegate<Action<Action, IErrorLog>>(_instance).Invoke(show, log);

        public void Dispose()
        {
            _closing.Set();
            _thread.Join(Limit);
        }
    }
}
