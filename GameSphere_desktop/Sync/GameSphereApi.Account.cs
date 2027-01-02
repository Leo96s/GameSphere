namespace GameSphere_desktop.Sync;

public sealed partial class GameSphereApi : IAccountSite
{
    public Task<IReadOnlyList<SiteCatalogGame>> SearchCatalogAsync(string title, CancellationToken cancellationToken) =>
        ReadAsync<List<SiteCatalogGame>, IReadOnlyList<SiteCatalogGame>>(
            $"/api/catalog/games?title={Uri.EscapeDataString(title)}", SiteDataRules.CleanCatalog, cancellationToken);

    public async Task<SiteGame> AddGameAsync(NewGame game, CancellationToken cancellationToken) =>
        SiteDataRules.Clean(await SendAsync<SiteGame>(
            HttpMethod.Post, "/api/library",
            new AddGameRequest(
                game.Title, game.Description, game.Genres, game.ReleaseDate, game.CardColor.ToString().ToLowerInvariant(),
                game.Status.ToString().ToLowerInvariant(), game.CatalogId),
            CurrentKey(), Repeat.IfNeverSent, answer => SiteDataRules.Clean(answer) is not null, cancellationToken))!;

    public Task<SiteSteam> SteamAsync(CancellationToken cancellationToken) =>
        ReadAsync<SiteSteam, SiteSteam>("/api/steam", SiteDataRules.Clean, cancellationToken);

    public Task<IReadOnlyList<SteamOwnedGame>> SteamGamesAsync(CancellationToken cancellationToken) =>
        ReadAsync<List<SteamOwnedGame>, IReadOnlyList<SteamOwnedGame>>(
            "/api/steam/games", SiteDataRules.CleanOwned, cancellationToken);

    // The site may have to ask the catalogue about each game.
    public Task<SteamImported> ImportSteamAsync(IReadOnlyList<int> appIds, CancellationToken cancellationToken) =>
        SendAsync<SteamImported>(
            HttpMethod.Post, "/api/steam/import", Json(new SteamImportRequest(appIds)), UploadTimeLimit, CurrentKey(), Repeat.IfNeverSent,
            answer => answer is { Added: >= 0, Skipped: >= 0 }, cancellationToken);

    // The site may have to send a save with it.
    public async Task SendContactAsync(ContactMessage message, CancellationToken cancellationToken) =>
        await SendAsync(
            HttpMethod.Post, "/api/contact",
            Json(new ContactRequest(
                message.Subject.ToString().ToLowerInvariant(), message.GameId, message.SaveId, message.Message, message.IncludeSave)),
            UploadTimeLimit, CurrentKey(), Repeat.IfNeverSent, cancellationToken);

    public Task<IReadOnlyList<SitePc>> PcsAsync(CancellationToken cancellationToken) =>
        ReadAsync<List<SitePc>, IReadOnlyList<SitePc>>("/api/devices", SiteDataRules.CleanPcs, cancellationToken);

    internal sealed record AddGameRequest(
        string Title, string Description, IReadOnlyList<string> Genres, DateOnly? ReleaseDate, string CardColor, string Status,
        int? CatalogId);

    internal sealed record SteamImportRequest(IReadOnlyList<int> AppIds);

    internal sealed record ContactRequest(string Subject, int? GameId, int? SaveId, string Message, bool IncludeSave);
}
