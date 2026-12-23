using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Steam;

namespace GameSphere_backend.Features.InstalledGames;

/// <summary>Finds the game of the library that an installed one is.</summary>
internal sealed class OwnedGames
{
    private readonly Dictionary<int, LibraryEntry> _bySteam = [];
    private readonly Dictionary<int, LibraryEntry> _byCatalog = [];
    private readonly Dictionary<string, LibraryEntry> _byTitle = [];

    public OwnedGames(IEnumerable<LibraryEntry> entries)
    {
        foreach (var entry in entries)
        {
            Add(entry);
        }
    }

    public void Add(LibraryEntry entry)
    {
        if (entry.SteamAppId is { } appId)
        {
            _bySteam.TryAdd(appId, entry);
        }

        if (entry.CatalogGameId is { } catalogId)
        {
            _byCatalog.TryAdd(catalogId, entry);
        }

        _byTitle.TryAdd(SteamService.Simplify(entry.Title), entry);
    }

    public LibraryEntry? Find(int? steamAppId, int? catalogId, string title, string? catalogTitle) =>
        (steamAppId is { } appId ? _bySteam.GetValueOrDefault(appId) : null)
        ?? (catalogId is { } id ? _byCatalog.GetValueOrDefault(id) : null)
        ?? _byTitle.GetValueOrDefault(SteamService.Simplify(title))
        ?? (catalogTitle is null ? null : _byTitle.GetValueOrDefault(SteamService.Simplify(catalogTitle)));
}
