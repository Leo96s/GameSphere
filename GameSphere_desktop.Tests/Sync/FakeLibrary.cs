using System.Collections.Concurrent;
using System.Text.Json;
using GameSphere_desktop.Storage;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>A site that recognises some games and keeps a library, as the plan of the server says.</summary>
internal sealed class FakeLibrary
{
    public const string Match = "/api/library/installed/match";
    public const string Import = "/api/library/installed/import";
    public const string Key = "gsd_0123456789abcdefghijklmnopqrstuvwxyzABCDEFG";
    private readonly Dictionary<string, (CatalogMatch? Match, CatalogMatch[] Candidates)> _catalog = [];

    public FakeLibrary() => Handler = new FakeHandler(Answer);

    public FakeHandler Handler { get; }

    public ManualClock Clock { get; } = new();

    public MemoryKeyStore Store { get; } = new();

    /// <summary>Answers instead of the site, when it does not return null.</summary>
    public Func<SentRequest, HttpResponseMessage?>? Before { get; set; }

    /// <summary>The title in the library to its number.</summary>
    public ConcurrentDictionary<string, int> Owned { get; } = [];

    public DeviceKey? DeviceKey { get; private set; }

    public static CatalogMatch Entry(int id, string title, int? year = null) =>
        new(id, title, $"https://images.igdb.com/igdb/image/upload/t_cover_big_2x/co{id}.jpg", year);

    public void Known(string title, int catalogId, int? year = null) => _catalog[title] = (Entry(catalogId, title, year), []);

    public void Doubtful(string title, params CatalogMatch[] candidates) => _catalog[title] = (null, candidates);

    public void Known(string title, CatalogMatch match, params CatalogMatch[] candidates) => _catalog[title] = (match, candidates);

    public LibraryImporter Importer(LocalState state, IErrorLog log, IKeyStore? store = null)
    {
        Assert.True(ServerAddress.TryParse("https://games.example.com", out var address));
        DeviceKey = new DeviceKey(store ?? Store, address);
        Assert.True(DeviceKey.SaveAsync(Key).IsCompletedSuccessfully);
        return new LibraryImporter(new GameSphereApi(Handler, address, () => DeviceKey.Current, Clock), state, DeviceKey, log);
    }

    /// <summary>The games of each request to a path.</summary>
    public List<List<JsonElement>> Sent(string path) =>
        [.. Handler.Requests.Where(request => request.Path == path).Select(request => Games(request))];

    public List<string> SentTitles(string path) => [.. Sent(path).SelectMany(games => games).Select(Title)];

    public static List<JsonElement> Games(SentRequest request) =>
        [.. JsonDocument.Parse(request.Body).RootElement.GetProperty("games").EnumerateArray()];

    public static string Title(JsonElement game) => game.GetProperty("title").GetString()!;

    private HttpResponseMessage Answer(SentRequest request)
    {
        if (Before?.Invoke(request) is { } other)
        {
            return other;
        }

        var games = Games(request).Select(Title).ToList();
        return FakeHandler.Json(JsonSerializer.Serialize(
            request.Path == Match ? games.Select(Recognise).ToList() : (object)games.Select(Add).ToList(), JsonSerializerOptions.Web));
    }

    private MatchedGame Recognise(string title)
    {
        var (match, candidates) = _catalog.GetValueOrDefault(title, (null, []));
        return new MatchedGame(Owned.TryGetValue(title, out var id) ? id : null, match, candidates);
    }

    private ImportedGame Add(string title)
    {
        var isNew = Owned.TryAdd(title, 1000 + Owned.Count);
        return new ImportedGame(Owned[title], isNew);
    }
}
