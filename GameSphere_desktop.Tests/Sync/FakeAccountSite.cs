using GameSphere_desktop.Sync;

namespace GameSphere_desktop.Tests.Sync;

/// <summary>Steam, the catalogue, the contact and the PCs of an account, without a network.</summary>
internal sealed class FakeAccountSite(FakeSite site) : IAccountSite
{
    private static readonly DateTimeOffset Then = new(2026, 12, 20, 21, 40, 0, TimeSpan.Zero);

    /// <summary>What was asked, in order.</summary>
    public List<string> Asked { get; } = [];

    /// <summary>Runs before each answer. A test holds it, or throws from it.</summary>
    public Func<string, Task> Before { get; set; } = _ => Task.CompletedTask;

    public List<SiteCatalogGame> Catalog { get; } =
    [
        new(1, "Hades", "Out of the underworld.", ["action"], new DateOnly(2020, 9, 17), null),
        new(2, "Hades II", "", ["action"], new DateOnly(2025, 9, 25), null),
    ];

    public SiteSteam Steam { get; set; } = new(true, true, Then, 2);

    public List<SteamOwnedGame> Owned { get; } =
    [
        new(10, "Celeste", 720, true), new(20, "GRIS", 240, false), new(30, "Terraria", 5295, false), new(40, "INSIDE", 0, false),
    ];

    public List<NewGame> Added { get; } = [];

    public List<IReadOnlyList<int>> Imports { get; } = [];

    public List<ContactMessage> Messages { get; } = [];

    public List<SitePc> Pcs { get; } =
    [
        new(2, "Portátil", "windows", Then.AddDays(-90), Then.AddDays(-3)),
        new(1, "Sala", "linux", Then.AddDays(-30), Then),
    ];

    public async Task<IReadOnlyList<SiteCatalogGame>> SearchCatalogAsync(string title, CancellationToken cancellationToken)
    {
        await AskAsync($"catalog {title}");
        return [.. Catalog.Where(game => game.Title.Contains(title, StringComparison.OrdinalIgnoreCase))];
    }

    public async Task<SiteGame> AddGameAsync(NewGame game, CancellationToken cancellationToken)
    {
        await AskAsync($"add {game.Title}");
        if (site.Games.Any(found => found.Title.Equals(game.Title, StringComparison.OrdinalIgnoreCase)))
        {
            throw new ApiException(ApiFailure.Rejected, "title_taken", status: 409);
        }

        Added.Add(game);
        return Keep(game.Title) with { Progress = null };
    }

    /// <summary>A game that went into the account.</summary>
    public SiteGame Keep(string title)
    {
        var added = FakeSite.Game(200 + site.Games.Count, title);
        site.Games.Add(added);
        return added;
    }

    public async Task<SiteSteam> SteamAsync(CancellationToken cancellationToken)
    {
        await AskAsync("steam status");
        return Steam;
    }

    public async Task<IReadOnlyList<SteamOwnedGame>> SteamGamesAsync(CancellationToken cancellationToken)
    {
        await AskAsync("steam games");
        return [.. Owned];
    }

    public async Task<SteamImported> ImportSteamAsync(IReadOnlyList<int> appIds, CancellationToken cancellationToken)
    {
        await AskAsync($"steam import {appIds.Count}");
        Imports.Add([.. appIds]);
        for (var i = 0; i < Owned.Count; i++)
        {
            if (appIds.Contains(Owned[i].AppId))
            {
                Keep(Owned[i].Name);
                Owned[i] = Owned[i] with { IsInLibrary = true };
            }
        }

        return new SteamImported(appIds.Count, 0);
    }

    public async Task SendContactAsync(ContactMessage message, CancellationToken cancellationToken)
    {
        Messages.Add(message);
        await AskAsync("contact");
    }

    public async Task<IReadOnlyList<SitePc>> PcsAsync(CancellationToken cancellationToken)
    {
        await AskAsync("pcs");
        return [.. Pcs];
    }

    public async Task<LinkedPc> CheckAsync(CancellationToken cancellationToken)
    {
        await AskAsync("current");
        return new LinkedPc(1, "Sala");
    }

    private Task AskAsync(string what)
    {
        lock (Asked)
        {
            Asked.Add(what);
        }

        return Before(what);
    }
}
