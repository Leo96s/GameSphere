using GameSphere_desktop.Discovery;

namespace GameSphere_desktop.Sync;

/// <summary>
/// Some games, to find which entries of this PC are of one of them: the same Steam number, the same identity in a store
/// or the same simplified title, as <see cref="KnownGames"/> compares them.
/// </summary>
internal sealed class SameGames
{
    private readonly HashSet<string> _titles = [];
    private readonly HashSet<int> _steam = [];
    private readonly HashSet<HeroicGame> _heroic = [];

    private readonly HashSet<int> _catalog = [];

    /// <summary>An equal title is not enough for two games with different Steam numbers.</summary>
    public bool SteamTellsApart { get; init; }

    public void Add(RemovedGame removed)
    {
        foreach (var title in removed.Titles)
        {
            Add(title);
        }

        _steam.UnionWith(removed.SteamAppIds);
        _heroic.UnionWith(removed.Heroic);
        if (removed.CatalogId is { } catalog)
        {
            _catalog.Add(catalog);
        }
    }

    /// <summary>One of these is that removed game, as the person who adds it again means it.</summary>
    public bool Has(RemovedGame removed) =>
        (removed.CatalogId is { } catalog && _catalog.Contains(catalog))
        || removed.SteamAppIds.Any(_steam.Contains)
        || removed.Heroic.Any(_heroic.Contains)
        || removed.Titles.Any(title => GameTitle.Key(title, isProgram: false) is { } key && _titles.Contains(key));

    public void Add(string title, bool isProgram = false, int? steamAppId = null, HeroicGame? heroic = null, int? catalogId = null)
    {
        if (catalogId is { } catalog)
        {
            _catalog.Add(catalog);
        }

        if (GameTitle.Key(title, isProgram) is { } key)
        {
            _titles.Add(key);
        }

        if (steamAppId is { } appId)
        {
            _steam.Add(appId);
        }

        if (heroic is not null)
        {
            _heroic.Add(heroic);
        }
    }

    public bool Has(LocalGame game) =>
        (game.SteamAppId is { } appId && _steam.Contains(appId))
        || (game.Heroic is { } heroic && _heroic.Contains(heroic))
        || (game.CatalogId is { } catalog && _catalog.Contains(catalog))
        || (!(SteamTellsApart && game.SteamAppId is not null && _steam.Count > 0)
            && GameTitle.Key(game.Title, game.IsProgram) is { } key && _titles.Contains(key));
}
