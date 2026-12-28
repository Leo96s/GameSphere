namespace GameSphere_desktop.Sync;

/// <summary>
/// The catalogue, Steam, the contact and the PCs of the account, with the key of this PC. Every failure is an
/// <see cref="ApiException"/>.
/// </summary>
public interface IAccountSite
{
    Task<IReadOnlyList<SiteCatalogGame>> SearchCatalogAsync(string title, CancellationToken cancellationToken);

    /// <summary>The game that comes back has no <see cref="SiteGame.Progress"/>.</summary>
    Task<SiteGame> AddGameAsync(NewGame game, CancellationToken cancellationToken);

    Task<SiteSteam> SteamAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<SteamOwnedGame>> SteamGamesAsync(CancellationToken cancellationToken);

    Task<SteamImported> ImportSteamAsync(IReadOnlyList<int> appIds, CancellationToken cancellationToken);

    Task SendContactAsync(ContactMessage message, CancellationToken cancellationToken);

    Task<IReadOnlyList<SitePc>> PcsAsync(CancellationToken cancellationToken);

    /// <summary>Which of the PCs is this one.</summary>
    Task<LinkedPc> CheckAsync(CancellationToken cancellationToken);
}
