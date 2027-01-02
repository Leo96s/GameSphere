using System.Net;

namespace GameSphere_desktop.Sync;

public sealed partial class GameSphereApi : IEditSite
{
    public Task<SiteGame> SetStatusAsync(int gameId, SiteGameStatus status, CancellationToken cancellationToken) =>
        ChangeAsync(HttpMethod.Put, gameId, "status", new StatusRequest(status.ToString().ToLowerInvariant()), cancellationToken);

    public Task<SiteGame> SetColourAsync(int gameId, SiteCardColor colour, CancellationToken cancellationToken) =>
        ChangeAsync(HttpMethod.Put, gameId, "color", new ColourRequest(colour.ToString().ToLowerInvariant()), cancellationToken);

    public Task<SiteGame> SaveReviewAsync(int gameId, int score, string text, CancellationToken cancellationToken) =>
        ChangeAsync(HttpMethod.Put, gameId, "review", new ReviewRequest(score, text), cancellationToken);

    public Task<SiteGame> DeleteReviewAsync(int gameId, CancellationToken cancellationToken) =>
        ChangeAsync(HttpMethod.Delete, gameId, "review", null, cancellationToken);

    public Task<SiteGame> SetHoursAsync(int gameId, int minutes, CancellationToken cancellationToken) =>
        ChangeAsync(HttpMethod.Put, gameId, "hours", new HoursRequest(minutes), cancellationToken);

    public Task<SiteGame> SelectHoursAsync(int gameId, SitePlayTimeSource source, CancellationToken cancellationToken) =>
        ChangeAsync(HttpMethod.Put, gameId, "hours/source", new HoursSourceRequest(source.ToString().ToLowerInvariant()), cancellationToken);

    public async Task<SiteGame> ImportHoursAsync(int gameId, string fileName, byte[] content, CancellationToken cancellationToken) =>
        SiteDataRules.Clean(await SendAsync<SiteGame>(HttpMethod.Post, $"/api/library/{gameId}/hours/import", File(fileName, content), UploadTimeLimit,
            CurrentKey(), Repeat.IfNeverSent, IsOf(gameId), cancellationToken))!;

    public async Task<SiteGame> ChooseSteamGameAsync(int gameId, int appId, CancellationToken cancellationToken) =>
        SiteDataRules.Clean(await SendAsync<SiteGame>(
            HttpMethod.Put, $"/api/steam/games/{appId}/library/{gameId}", null, CurrentKey(), Repeat.Always, IsOf(gameId),
            cancellationToken))!;

    public async Task<SiteGame> SetCoverAsync(int gameId, string fileName, byte[] content, CancellationToken cancellationToken) =>
        SiteDataRules.Clean(await SendAsync<SiteGame>(HttpMethod.Put, $"/api/library/{gameId}/cover", File(fileName, content), UploadTimeLimit,
            CurrentKey(), Repeat.Always, IsOf(gameId), cancellationToken))!;

    /// <summary>A game that was already gone counts as removed.</summary>
    public Task RemoveGameAsync(int gameId, CancellationToken cancellationToken) =>
        RemoveAsync($"/api/library/{gameId}", "game_not_found", cancellationToken);

    public Task<UploadedSave> SendSaveAsync(
        int gameId, string fileName, byte[] content, IProgress<double>? progress, CancellationToken cancellationToken,
        DateTimeOffset? modifiedAt = null) =>
        PostSaveAsync(gameId, fileName, content, modifiedAt, progress, cancellationToken);

    public async Task<byte[]> SaveContentAsync(int gameId, int saveId, CancellationToken cancellationToken) =>
        await SendAsync(HttpMethod.Get, $"/api/library/{gameId}/saves/{saveId}/content", Json(null), UploadTimeLimit, CurrentKey(),
            Repeat.Always, cancellationToken);

    public Task DeleteSaveAsync(int gameId, int saveId, CancellationToken cancellationToken) =>
        RemoveAsync($"/api/library/{gameId}/saves/{saveId}", "save_not_found", cancellationToken);

    public Task<SiteStorage> StorageAsync(CancellationToken cancellationToken) =>
        ReadAsync<SiteStorage, SiteStorage>("/api/library/storage", SiteDataRules.Clean, cancellationToken);

    private async Task RemoveAsync(string path, string goneCode, CancellationToken cancellationToken)
    {
        try
        {
            await SendAsync(HttpMethod.Delete, path, null, CurrentKey(), Repeat.Always, cancellationToken);
        }
        catch (ApiException exception) when (exception.Status == (int)HttpStatusCode.NotFound && exception.Code == goneCode)
        {
            // It was already gone, which is what was wanted.
        }
    }

    public Task<CareerAnswer> WriteCareerAsync(int gameId, CareerTotals totals, CancellationToken cancellationToken) =>
        SendAsync<CareerAnswer>(HttpMethod.Put, $"/api/library/{gameId}/career", totals, CurrentKey(), Repeat.Always,
            answer => answer.Career?.Totals is not null, cancellationToken);

    private async Task<SiteGame> ChangeAsync(
        HttpMethod method, int gameId, string what, object? body, CancellationToken cancellationToken) =>
        SiteDataRules.Clean(await SendAsync<SiteGame>(
            method, $"/api/library/{gameId}/{what}", body, CurrentKey(), Repeat.Always, IsOf(gameId), cancellationToken))!;

    private static Func<SiteGame, bool> IsOf(int gameId) => answer => SiteDataRules.Clean(answer) is { } game && game.Id == gameId;

    internal sealed record StatusRequest(string Status);

    internal sealed record ColourRequest(string Color);

    internal sealed record ReviewRequest(int Score, string Text);

    internal sealed record HoursRequest(int Minutes);

    internal sealed record HoursSourceRequest(string Source);

    private sealed class ProgressContent(byte[] content, IProgress<double>? progress) : HttpContent
    {
        private const int Chunk = 64 * 1024;

        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            SerializeToStreamAsync(stream, context, CancellationToken.None);

        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken cancellationToken)
        {
            for (var sent = 0; sent < content.Length;)
            {
                var size = Math.Min(Chunk, content.Length - sent);
                await stream.WriteAsync(content.AsMemory(sent, size), cancellationToken);
                sent += size;
                progress?.Report((double)sent / content.Length);
            }
        }

        protected override bool TryComputeLength(out long length)
        {
            length = content.Length;
            return true;
        }
    }
}
