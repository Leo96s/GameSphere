using GameSphere_backend.Features.Library;
using GameSphere_backend.Features.Steam;

namespace GameSphere_backend.Features.InstalledGames;

/// <summary>Finds the game of the library that an installed one is.</summary>
internal sealed class OwnedGames
{
    private readonly Dictionary<int, LibraryEntry> _bySteam = [];
    private readonly Dictionary<int, LibraryEntry> _byCatalog = [];
    private readonly Dictionary<string, List<LibraryEntry>> _byTitle = [];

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

        var title = SteamService.Simplify(entry.Title);
        if (!_byTitle.TryGetValue(title, out var sameTitle))
        {
            _byTitle[title] = sameTitle = [];
        }

        sameTitle.Add(entry);
    }

    /// <summary>The title only counts when the catalogue does not say that they are different games.</summary>
    public LibraryEntry? Find(int? steamAppId, int? catalogId, string title, string? catalogTitle) =>
        (steamAppId is { } appId ? _bySteam.GetValueOrDefault(appId) : null)
        ?? (catalogId is { } id ? _byCatalog.GetValueOrDefault(id) : null)
        ?? FindByTitle(title, catalogId)
        ?? (catalogTitle is null ? null : FindByTitle(catalogTitle, catalogId));

    public bool HasTitle(string title) => _byTitle.ContainsKey(SteamService.Simplify(title));

    /// <summary>The title or, when another game has it, the title with the year. A number is added if that is not enough.</summary>
    public string FreeTitle(string title, int? year)
    {
        if (!HasTitle(title))
        {
            return title;
        }

        var name = year is { } known ? WithSuffix(title, known) : title;
        var free = name;
        for (var number = 2; HasTitle(free); number++)
        {
            free = WithSuffix(name, number);
        }

        return free;
    }

    private static string WithSuffix(string title, int number)
    {
        var suffix = $" ({number})";
        var length = Math.Min(title.Length, LibraryEntry.MaxTitleLength - suffix.Length);
        // Never half of a character made of two.
        return title[..(length > 0 && char.IsHighSurrogate(title[length - 1]) ? length - 1 : length)] + suffix;
    }

    private LibraryEntry? FindByTitle(string title, int? catalogId) =>
        _byTitle.GetValueOrDefault(SteamService.Simplify(title))?.Find(entry =>
            catalogId is null || entry.CatalogGameId is null || entry.CatalogGameId == catalogId);
}
