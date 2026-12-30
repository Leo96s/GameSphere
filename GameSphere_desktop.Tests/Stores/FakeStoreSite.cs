using System.Collections.Concurrent;
using GameSphere_desktop.Records;
using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Stores;

/// <summary>The part of the site about the hours of the stores, without a network. It keeps the highest total of each game.</summary>
internal sealed class FakeStoreSite : IStoreSite
{
    private readonly ConcurrentQueue<string> _asked = new();

    /// <summary>What was asked, in order.</summary>
    public IReadOnlyList<string> Asked => [.. _asked];

    public IReadOnlyList<string> Sends => [.. _asked.Where(what => what.StartsWith("put ", StringComparison.Ordinal))];

    public ConcurrentDictionary<(int Game, string Store), int> Hours { get; } = new();

    /// <summary>Runs before each answer. A test holds it, or throws from it.</summary>
    public Func<string, Task> Before { get; set; } = _ => Task.CompletedTask;

    public int SteamUpdated { get; set; }

    public Dictionary<string, MatchedGame> Matches { get; } = [];

    public ConcurrentDictionary<string, int> Library { get; } = new();

    public List<GameToImport> Imported { get; } = [];

    public async Task<int> SyncSteamAsync(CancellationToken cancellationToken)
    {
        await AskAsync("steam");
        return SteamUpdated;
    }

    public async Task<SitePlayTime> SendStoreHoursAsync(int gameId, string store, int minutes, CancellationToken cancellationToken)
    {
        await AskAsync($"put {gameId} {store} {minutes}");
        Hours.AddOrUpdate((gameId, store), minutes, (_, old) => Math.Max(old, minutes));
        return new SitePlayTime(Hours.Where(hours => hours.Key.Game == gameId).Max(hours => hours.Value));
    }

    public async Task<SitePlayTime> SendOfficialSteamHoursAsync(
        int gameId, int steamAppId, int minutes, CancellationToken cancellationToken)
    {
        await AskAsync($"put {gameId} steam-official {minutes} of {steamAppId}");
        Hours.AddOrUpdate((gameId, "steam-official"), minutes, (_, old) => Math.Max(old, minutes));
        return new SitePlayTime(Hours.Where(hours => hours.Key.Game == gameId).Max(hours => hours.Value));
    }

    public async Task<SteamRecordAnswer> SendSteamRecordAsync(
        int gameId, int steamAppId, IReadOnlyList<RecordedAchievement> achievements, CancellationToken cancellationToken)
    {
        await AskAsync($"record {gameId} {steamAppId} {string.Join(',', achievements.Select(found => found.Name))}");
        return new SteamRecordAnswer([new UnlockedAchievement(1, 50)], 0);
    }

    public async Task RemoveEpicHoursAsync(CancellationToken cancellationToken)
    {
        await AskAsync("delete epic");
        foreach (var key in Hours.Keys.Where(key => key.Store == "epic"))
        {
            Hours.TryRemove(key, out _);
        }
    }

    public async Task<IReadOnlyList<MatchedGame>> MatchAsync(IReadOnlyList<GameToMatch> games, CancellationToken cancellationToken)
    {
        await AskAsync("match " + string.Join(", ", games.Select(game => game.Title)));
        return [.. games.Select(game => Matches.GetValueOrDefault(game.Title) ?? new MatchedGame(null, null, []))];
    }

    public async Task<IReadOnlyList<ImportedGame>> ImportAsync(IReadOnlyList<GameToImport> games, CancellationToken cancellationToken)
    {
        await AskAsync("import " + string.Join(", ", games.Select(game => game.Title)));
        Imported.AddRange(games);
        return
        [
            .. games.Select(game =>
            {
                var isNew = Library.TryAdd(game.Title, 500 + Library.Count);
                return new ImportedGame(Library[game.Title], isNew);
            }),
        ];
    }

    private Task AskAsync(string what)
    {
        _asked.Enqueue(what);
        return Before(what);
    }
}
