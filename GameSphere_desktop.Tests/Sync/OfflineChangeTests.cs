using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using GameSphere_desktop.Discovery;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>
/// The changes kept in this PC against a server with the rules of the real one, with cuts at random: no connection,
/// answers lost, the app ended without closing, and changes made elsewhere. At the end the server is as the model says.
/// </summary>
public sealed partial class OfflineChangeTests
{
    private const int Games = 2;

    [Fact]
    public async Task The_server_ends_as_the_model_whatever_is_cut()
    {
        for (var seed = 1; seed <= 200; seed++)
        {
            try
            {
                await StoryAsync(seed);
            }
            catch (Exception exception)
            {
                Assert.Fail($"Seed {seed}: {exception}");
            }
        }
    }

    [Fact]
    public void A_queue_of_before_loads_whole_and_a_damaged_change_loses_only_itself()
    {
        using var data = new TemporaryData();
        var path = data.Folder.FilePath("outbox.json");
        var (session, kept) = (Guid.NewGuid(), Guid.NewGuid());
        File.WriteAllText(path, $$"""
            {"version":1,"sessions":[{"key":"{{session}}","game":"{{Guid.NewGuid()}}","startedAt":"2026-12-30T10:00:00+00:00",
            "minutes":5,"sentMinutes":-1,"isOpen":false}],"saves":[],"reports":[],"changes":[
            {"id":"{{Guid.NewGuid()}}","gameId":1,"title":"A","field":"nonsense","madeAt":"2026-12-30T10:00:00+00:00"},
            {"id":"{{Guid.NewGuid()}}","gameId":1,"title":"A","field":"status","value":"Nothing","madeAt":"2026-12-30T10:00:00+00:00"},
            7,
            {"id":"{{kept}}","gameId":1,"title":"A","field":"hours","minutes":3,"madeAt":"2026-12-30T10:00:00+00:00"}]}
            """);

        var outbox = new Outbox(data.Folder, new MemoryLog());

        Assert.Equal(session, Assert.Single(outbox.Sessions).Key);
        Assert.Equal(kept, Assert.Single(outbox.Changes).Id);
        Assert.False(File.Exists(path + ".bad"));
    }

    private static async Task StoryAsync(int seed)
    {
        var random = new Random(seed);
        using var data = new TemporaryData();
        var clock = new ManualClock();
        var skew = TimeSpan.FromSeconds(random.Next(6) switch { 0 => 0, 1 => -3600, 2 => 3600, 3 => 600, 4 => -420, _ => 5 });
        var server = new Server(clock, random, skew);
        var model = new Model();
        var app = new App(data, server);
        // In some stories one change gets a failure of the server until the end.
        server.Poisons = random.Next(4) == 0;
        for (var step = 0; step < 25; step++)
        {
            clock.Advance(TimeSpan.FromMinutes(1 + random.Next(30)));
            var game = random.Next(Games);
            var field = (ChangeField)random.Next(5);
            switch (random.Next(9))
            {
                case 0 or 1 or 2:
                    var change = Make(game + 1, field, random, clock.GetUtcNow());
                    // Cut before the write: nothing was kept, so nothing is expected.
                    if (random.Next(10) == 0)
                    {
                        File.WriteAllText(data.Folder.FilePath("outbox.json.tmp"), "{\"version\":");
                        app = new App(data, server);
                        break;
                    }

                    app.Outbox.QueueChange(change);
                    model.Changed(game, change, clock.GetUtcNow() - skew);
                    // Cut after the write, before the request.
                    if (random.Next(5) == 0)
                    {
                        app = new App(data, server);
                    }
                    else if (random.Next(3) > 0)
                    {
                        app = await app.DirectAsync(data, change);
                    }

                    break;
                case 3:
                    app = await app.SendAsync(data);
                    break;
                case 4:
                    server.IsDown = !server.IsDown;
                    break;
                case 5:
                    app = new App(data, server);
                    break;
                case 6:
                    var elsewhere = Make(game + 1, field, random, clock.GetUtcNow() - skew);
                    // What of the same column had not arrived is the older, and loses.
                    model.Lose(game, field, server.Games[game]);
                    server.Apply(game, elsewhere, clock.GetUtcNow() - skew);
                    model.Changed(game, elsewhere, clock.GetUtcNow() - skew);
                    break;
                default:
                    // Played now, by the clock of this PC.
                    app.Outbox.Record(Guid.NewGuid(), app.Local(game), clock.GetUtcNow(), 1 + random.Next(20), isOpen: false);
                    var session = app.Outbox.Sessions[^1];
                    model.Played(game, session.Key, session.StartedAt - skew, session.Minutes);
                    break;
            }
        }

        server.IsDown = false;
        server.IsCutting = false;
        clock.Advance(TimeSpan.FromMinutes(1));
        app = new App(data, server);
        app = await app.SendAsync(data);

        // What fails by itself holds back only what shares its time, never a session.
        Assert.Empty(app.Outbox.Sessions);
        Assert.All(app.Outbox.Changes, change => Assert.Equal(
            server.Poisoned, (change.GameId, Column(change.Field))));
        server.Poisons = false;
        app = await app.SendAsync(data);

        Assert.Empty(app.Outbox.Changes);
        Assert.Empty(app.Outbox.Sessions);
        for (var game = 0; game < Games; game++)
        {
            Assert.Equal(model.Games[game].Shown(), server.Games[game].Shown());
        }
    }

    // The hours, written or chosen, share a column of the site.
    private static ChangeField Column(ChangeField field) => field == ChangeField.HoursSource ? ChangeField.Hours : field;

    private static PendingChange Make(int gameId, ChangeField field, Random random, DateTimeOffset at) => field switch
    {
        ChangeField.Status => PendingChange.Status(gameId, "G", (SiteGameStatus)random.Next(3), at),
        ChangeField.Colour => PendingChange.Colour(gameId, "G", (SiteCardColor)random.Next(3), at),
        ChangeField.Review => random.Next(3) == 0
            ? PendingChange.Review(gameId, "G", null, null, at)
            : PendingChange.Review(gameId, "G", random.Next(11), $"t{random.Next(100)}", at),
        ChangeField.Hours => PendingChange.Hours(gameId, "G", random.Next(1000), at),
        _ => PendingChange.Source(gameId, "G", random.Next(2) == 0 ? SitePlayTimeSource.Manual : SitePlayTimeSource.Pc, at),
    };

    // What the site keeps of a game: the value of each field with the time it was made.
    private sealed class Record
    {
        public Dictionary<ChangeField, (string Value, DateTimeOffset At)> Fields { get; } = [];

        public Dictionary<Guid, (DateTimeOffset StartedAt, int Minutes)> Sessions { get; } = [];

        // The start of a session is kept by the clock of the site, corrected by the app.
        public string Shown()
        {
            var values = string.Join(' ', Enum.GetValues<ChangeField>().Where(field => field != ChangeField.Hours)
                .Select(field => Fields.TryGetValue(field, out var found) ? found.Value : "-"));
            var typed = Fields.TryGetValue(ChangeField.Hours, out var hours) ? hours : default;
            // Those played after the hours were written add to them.
            var after = Sessions.Values.Where(session => typed.Value is not null && session.StartedAt > typed.At)
                .Sum(session => session.Minutes);
            return $"{values} hours={typed.Value}+{after} sessions={Sessions.Values.Sum(session => session.Minutes)}";
        }

        public static string Of(PendingChange change) => change.Field switch
        {
            ChangeField.Review => $"{change.Score}:{change.Text}",
            ChangeField.Hours => $"{change.Minutes}",
            _ => change.Value!,
        };
    }

    // The newest change of each field wins, by the real time it was made.
    private sealed class Model
    {
        public Record[] Games { get; } = [new(), new()];

        public void Changed(int game, PendingChange change, DateTimeOffset at)
        {
            if (!Games[game].Fields.TryGetValue(change.Field, out var found) || found.At <= at)
            {
                Games[game].Fields[change.Field] = (Record.Of(change), at);
            }
        }

        public void Lose(int game, ChangeField field, Record site)
        {
            foreach (var other in Enum.GetValues<ChangeField>().Where(other => Column(other) == Column(field)))
            {
                if (site.Fields.TryGetValue(other, out var found))
                {
                    Games[game].Fields[other] = found;
                }
                else
                {
                    Games[game].Fields.Remove(other);
                }
            }
        }

        public void Played(int game, Guid key, DateTimeOffset startedAt, int minutes) =>
            Games[game].Sessions[key] = (startedAt, minutes);
    }

    // The rules of the server: one time for each column, a newer one refuses, the same value is accepted.
    private sealed partial class Server(ManualClock clock, Random random, TimeSpan skew) : HttpMessageHandler
    {
        private readonly Dictionary<(int, ChangeField), DateTimeOffset> _times = [];
        private TaskCompletionSource _died = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Record[] Games { get; } = [new(), new()];

        public ManualClock Clock => clock;

        public bool IsDown { get; set; }

        public bool IsCutting { get; set; } = true;

        public bool Poisons { get; set; }

        /// <summary>The change that always fails: the first one asked for.</summary>
        public (int, ChangeField)? Poisoned { get; private set; }

        /// <summary>Ends when a request decides that the app dies in its middle.</summary>
        public Task Died
        {
            get
            {
                if (_died.Task.IsCompleted)
                {
                    _died = new(TaskCreationOptions.RunContinuationsAsynchronously);
                }

                return _died.Task;
            }
        }

        private DateTimeOffset Now => clock.GetUtcNow() - skew;

        public bool Apply(int game, PendingChange change, DateTimeOffset at)
        {
            var key = (game, Column(change.Field));
            var value = Record.Of(change);
            if (_times.TryGetValue(key, out var newest) && newest > at)
            {
                return Games[game].Fields.TryGetValue(change.Field, out var same) && same.Value == value;
            }

            _times[key] = at;
            // The value keeps the time of the typed hours, which is what the sessions are compared with.
            Games[game].Fields[change.Field] = (value, at);
            return true;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var fate = IsCutting ? random.Next(20) : 19;
            if (IsDown || fate == 0)
            {
                throw new HttpRequestException("down");
            }

            if (fate == 1)
            {
                return Answer(HttpStatusCode.TooManyRequests, "{}");
            }

            if (fate == 2)
            {
                return Answer(HttpStatusCode.InternalServerError, "{}");
            }

            if (fate == 3)
            {
                return await DieAsync();
            }

            var response = await HandleAsync(request, cancellationToken);
            // The server did it, and the answer never arrived.
            return fate switch
            {
                4 => throw new HttpRequestException("lost"),
                5 => await DieAsync(),
                _ => response,
            };
        }

        private Task<HttpResponseMessage> DieAsync()
        {
            _died.TrySetResult();
            return new TaskCompletionSource<HttpResponseMessage>().Task;
        }

        private async Task<HttpResponseMessage> HandleAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path == "/api/devices/current")
            {
                return Answer(HttpStatusCode.OK, """{"id":1,"name":"PC","account":{"username":"a"}}""");
            }

            var parts = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
            var game = int.Parse(parts[2]) - 1;
            if (Poisons && parts[3] != "sessions")
            {
                var column = parts[3] switch
                {
                    "status" => ChangeField.Status,
                    "color" => ChangeField.Colour,
                    "review" => ChangeField.Review,
                    _ => ChangeField.Hours,
                };
                Poisoned ??= (game + 1, column);
                if (Poisoned == (game + 1, column))
                {
                    return Answer(HttpStatusCode.InternalServerError, "{}");
                }
            }

            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            if (parts[3] == "sessions")
            {
                var started = DateTimeOffset.Parse(Field(body, "startedAt"));
                var key = Guid.Parse(parts[4]);
                var start = Games[game].Sessions.TryGetValue(key, out var known) ? known.StartedAt : started;
                // As the real one: a start still to come is refused.
                if (start > Now + TimeSpan.FromMinutes(5))
                {
                    return Answer(HttpStatusCode.BadRequest, """{"code":"session_invalid"}""");
                }

                Games[game].Sessions[key] = (start, int.Parse(Field(body, "minutes")));
                return Answer(HttpStatusCode.OK, """{"unlocked":[]}""");
            }

            var at = Now;
            if (request.RequestUri.Query.StartsWith("?changedAt=", StringComparison.Ordinal))
            {
                var said = DateTimeOffset.Parse(Uri.UnescapeDataString(request.RequestUri.Query[11..]));
                at = said < Now ? said : Now;
            }

            var id = game + 1;
            var change = string.Join('/', parts[3..]) switch
            {
                "status" => PendingChange.Status(id, "G", Enum.Parse<SiteGameStatus>(Field(body, "status"), true), at),
                "color" => PendingChange.Colour(id, "G", Enum.Parse<SiteCardColor>(Field(body, "color"), true), at),
                "review" => request.Method == HttpMethod.Delete
                    ? PendingChange.Review(id, "G", null, null, at)
                    : PendingChange.Review(id, "G", int.Parse(Field(body, "score")), Field(body, "text"), at),
                "hours" => PendingChange.Hours(id, "G", int.Parse(Field(body, "minutes")), at),
                _ => PendingChange.Source(id, "G", Enum.Parse<SitePlayTimeSource>(Field(body, "source"), true), at),
            };
            return Apply(game, change, at)
                ? Answer(HttpStatusCode.OK, $$"""
                    {"id":{{id}},"title":"G","genres":[],"cardColor":"sea","status":"playing","createdAt":"2026-01-01T00:00:00Z",
                    "updatedAt":"2026-01-01T00:00:00Z","playTime":{"sources":[]},"hasOwnCover":false}
                    """)
                : Answer(HttpStatusCode.Conflict, """{"code":"change_outdated"}""");
        }

        private static string Field(string body, string name) =>
            Regex.Match(body, $"\"{name}\":(\"(?<v>[^\"]*)\"|(?<v>[0-9]+))").Groups["v"].Value
                .Replace("\\u002B", "+", StringComparison.Ordinal);

        private HttpResponseMessage Answer(HttpStatusCode status, string json)
        {
            var response = new HttpResponseMessage(status) { Content = new StringContent(json) };
            response.Headers.Date = Now;
            return response;
        }
    }

    // One run of the app over the folder. Ending it is only forgetting it.
    private sealed class App
    {
        private readonly Server _server;
        private LocalState _state;
        private readonly GameSphereApi _api;
        private readonly OutboxSender _sender;

        public App(TemporaryData data, Server server)
        {
            _server = server;
            var log = new MemoryLog();
            var clock = server.Clock;
            _state = new LocalState(data.Folder, log);
            if (_state.Games.Count == 0)
            {
                _state.Merge([.. Enumerable.Range(1, Games).Select(number => new FoundGame($"Game {number}", GameStore.Steam, $"/games/{number}", number, 0, false))]);
                _state.Save();
                // As after the search sent them.
                var path = data.Folder.FilePath("state.json");
                var saved = JsonNode.Parse(File.ReadAllText(path))!;
                foreach (var game in saved["games"]!.AsArray())
                {
                    (game!["status"], game["gameId"]) = ("inLibrary", game["steamAppId"]!.GetValue<int>());
                }

                File.WriteAllText(path, saved.ToJsonString());
                _state = new LocalState(data.Folder, log);
            }

            Outbox = new Outbox(data.Folder, log);
            var address = ServerAddress.Default;
            var key = new DeviceKey(new MemoryKeyStore(), address, log);
            _api = new GameSphereApi(server, address, () => new string('a', 43), clock);
            _sender = new OutboxSender(_api, _state, Outbox, key, log);
        }

        public Outbox Outbox { get; }

        public Guid Local(int game) => _state.Games.First(found => found.GameId == game + 1).Id;

        public Task<App> DirectAsync(TemporaryData data, PendingChange change) => UnlessItDiesAsync(data, async () =>
        {
            try
            {
                await ChangeSending.SendAsync(_api, Outbox, change.GameId, change.Field, false, CancellationToken.None);
            }
            catch (ApiException)
            {
                // It stays, or the site refused it.
            }
        });

        public Task<App> SendAsync(TemporaryData data) => UnlessItDiesAsync(data, () => _sender.RunAsync(CancellationToken.None));

        private async Task<App> UnlessItDiesAsync(TemporaryData data, Func<Task> work)
        {
            var died = _server.Died;
            var working = work();
            if (await Task.WhenAny(working, died) == died)
            {
                return new App(data, _server);
            }

            await working;
            return this;
        }
    }
}
