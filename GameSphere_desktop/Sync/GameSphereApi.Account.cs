namespace GameSphere_desktop.Sync;

public sealed partial class GameSphereApi : IAccountSite
{
    public Task<IReadOnlyList<SiteCatalogGame>> SearchCatalogAsync(string title, CancellationToken cancellationToken) =>
        ReadAsync<List<SiteCatalogGame>, IReadOnlyList<SiteCatalogGame>>(
            $"/api/catalog/games?title={Uri.EscapeDataString(title)}", SiteDataRules.CleanCatalog, cancellationToken);

    public async Task<SiteGame> AddGameAsync(NewGame game, CancellationToken cancellationToken) =>
        SiteDataRules.Clean(await SendAsync<SiteGame>(
            HttpMethod.Post, "/api/library",
            new
            {
                game.Title, game.Description, game.Genres, game.ReleaseDate,
                cardColor = game.CardColor.ToString().ToLowerInvariant(),
                status = game.Status.ToString().ToLowerInvariant(),
                game.CatalogId,
            },
            CurrentKey(), Repeat.IfNeverSent, answer => SiteDataRules.Clean(answer) is not null, cancellationToken))!;

    public Task<SiteSteam> SteamAsync(CancellationToken cancellationToken) =>
        ReadAsync<SiteSteam, SiteSteam>("/api/steam", SiteDataRules.Clean, cancellationToken);

    public Task<IReadOnlyList<SteamOwnedGame>> SteamGamesAsync(CancellationToken cancellationToken) =>
        ReadAsync<List<SteamOwnedGame>, IReadOnlyList<SteamOwnedGame>>(
            "/api/steam/games", SiteDataRules.CleanOwned, cancellationToken);

    // The site may have to ask the catalogue about each game.
    public Task<SteamImported> ImportSteamAsync(IReadOnlyList<int> appIds, CancellationToken cancellationToken) =>
        SendAsync<SteamImported>(
            HttpMethod.Post, "/api/steam/import", Json(new { appIds }), UploadTimeLimit, CurrentKey(), Repeat.IfNeverSent,
            answer => answer is { Added: >= 0, Skipped: >= 0 }, cancellationToken);

    // The site may have to send a save with it.
    public async Task SendContactAsync(ContactMessage message, CancellationToken cancellationToken) =>
        await SendAsync(
            HttpMethod.Post, "/api/contact",
            Json(new
            {
                subject = message.Subject.ToString().ToLowerInvariant(), message.GameId, message.SaveId, message.Message,
                message.IncludeSave,
            }),
            UploadTimeLimit, CurrentKey(), Repeat.IfNeverSent, cancellationToken);

    public Task<IReadOnlyList<SitePc>> PcsAsync(CancellationToken cancellationToken) =>
        ReadAsync<List<SitePc>, IReadOnlyList<SitePc>>("/api/devices", SiteDataRules.CleanPcs, cancellationToken);
}
