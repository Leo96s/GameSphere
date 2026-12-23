using Microsoft.Extensions.Caching.Memory;

namespace GameSphere_backend.Features.Catalog;

/// <summary>Remembers recent searches for a day, so the same title is not asked again. Failures are not remembered.</summary>
public sealed class CatalogCache(IgdbClient client) : IDisposable
{
    private const int MaxEntries = 5000;
    private static readonly TimeSpan Lifetime = TimeSpan.FromHours(24);
    private readonly MemoryCache _cache = new(new MemoryCacheOptions { SizeLimit = MaxEntries });

    public async Task<IReadOnlyList<CatalogGameDetails>> SearchAsync(string title, CancellationToken cancellationToken)
    {
        var key = "search:" + title.Trim().ToLowerInvariant();
        if (_cache.TryGetValue(key, out IReadOnlyList<CatalogGameDetails>? known))
        {
            return known!;
        }

        var games = await client.SearchAsync(title, cancellationToken);
        Remember(key, games);
        foreach (var game in games)
        {
            Remember(game.Id, game);
        }

        return games;
    }

    public async Task<CatalogGameDetails?> FindAsync(int id, CancellationToken cancellationToken) =>
        _cache.TryGetValue(id, out CatalogGameDetails? known)
            ? known
            : (await client.FindAsync([id], cancellationToken)).FirstOrDefault(game => game.Id == id);

    /// <summary>The ones that the catalogue does not know are missing.</summary>
    public async Task<IReadOnlyDictionary<int, CatalogGameDetails>> FindManyAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken)
    {
        var games = new Dictionary<int, CatalogGameDetails>();
        foreach (var id in ids)
        {
            if (_cache.TryGetValue(id, out CatalogGameDetails? known))
            {
                games[id] = known!;
            }
        }

        var missing = ids.Where(id => !games.ContainsKey(id)).ToList();
        if (missing.Count > 0)
        {
            foreach (var game in await client.FindAsync(missing, cancellationToken))
            {
                games[game.Id] = game;
            }
        }

        return games;
    }

    public void Dispose() => _cache.Dispose();

    private void Remember<T>(object key, T value) =>
        _cache.Set(key, value, new MemoryCacheEntryOptions { Size = 1, AbsoluteExpirationRelativeToNow = Lifetime });
}
