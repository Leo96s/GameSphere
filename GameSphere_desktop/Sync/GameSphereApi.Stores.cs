using GameSphere_desktop.Records;

namespace GameSphere_desktop.Sync;

public sealed partial class GameSphereApi : IStoreSite
{
    public async Task<int> SyncSteamAsync(CancellationToken cancellationToken) =>
        // The site asks Steam before it answers, which can take long.
        (await SendAsync<SteamSynced>(HttpMethod.Post, "/api/steam/sync", () => null, UploadTimeLimit, CurrentKey(), Repeat.IfNeverSent,
            answer => answer.Updated >= 0, cancellationToken)).Updated;

    // A repeat that nobody sees would answer that the games were already there, and their hours would not follow.
    async Task<IReadOnlyList<ImportedGame>> IStoreSite.ImportAsync(
        IReadOnlyList<GameToImport> games, CancellationToken cancellationToken) =>
        await SendAsync<List<ImportedGame>>(HttpMethod.Post, "/api/library/installed/import", new ImportRequest(games), CurrentKey(),
            Repeat.IfNeverSent, answer => answer.Count == games.Count && answer.All(game => game is { GameId: > 0 }),
            cancellationToken);

    public Task<SitePlayTime> SendStoreHoursAsync(int gameId, string store, int minutes, CancellationToken cancellationToken) =>
        SendAsync<SitePlayTime>(HttpMethod.Put, $"/api/library/{gameId}/store-hours", new StoreHoursRequest(store, minutes), CurrentKey(), Repeat.Always,
            answer => answer.Minutes is null or >= 0, cancellationToken);

    public Task<SitePlayTime> SendOfficialSteamHoursAsync(
        int gameId, int steamAppId, int minutes, CancellationToken cancellationToken) =>
        SendAsync<SitePlayTime>(HttpMethod.Put, $"/api/library/{gameId}/store-hours",
            new SteamHoursRequest("steam-official", steamAppId, minutes), CurrentKey(), Repeat.Always,
            answer => answer.Minutes is null or >= 0, cancellationToken);

    public async Task RemoveEpicHoursAsync(CancellationToken cancellationToken) =>
        await SendAsync(HttpMethod.Delete, "/api/library/store-hours/epic", null, CurrentKey(), Repeat.Always, cancellationToken);

    public Task<SteamRecordAnswer> SendSteamRecordAsync(
        int gameId, int steamAppId, IReadOnlyList<RecordedAchievement> achievements, CancellationToken cancellationToken) =>
        SendAsync<SteamRecordAnswer>(HttpMethod.Put, $"/api/library/{gameId}/steam-record", new SteamRecordRequest(steamAppId, achievements),
            CurrentKey(), Repeat.Always, answer => answer.Earned is not null, cancellationToken);

    internal sealed record SteamSynced(int Updated);

    internal sealed record StoreHoursRequest(string Store, int Minutes);

    internal sealed record SteamHoursRequest(string Store, int SteamAppId, int Minutes);

    internal sealed record SteamRecordRequest(int SteamAppId, IReadOnlyList<RecordedAchievement> Achievements);
}
