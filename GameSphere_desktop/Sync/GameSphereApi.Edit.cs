using System.Collections.Concurrent;
using System.Globalization;
using System.Net;

namespace GameSphere_desktop.Sync;

public sealed partial class GameSphereApi : IEditSite
{
    public Task<SiteGame> SetStatusAsync(int gameId, SiteGameStatus status, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        ChangeAsync(HttpMethod.Put, gameId, "status", new StatusRequest(status.ToString().ToLowerInvariant()), cancellationToken, changedAt, correction);

    public Task<SiteGame> SetColourAsync(int gameId, SiteCardColor colour, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        ChangeAsync(HttpMethod.Put, gameId, "color", new ColourRequest(colour.ToString().ToLowerInvariant()), cancellationToken, changedAt, correction);

    public Task<SiteGame> SaveReviewAsync(int gameId, int score, string text, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        ChangeAsync(HttpMethod.Put, gameId, "review", new ReviewRequest(score, text), cancellationToken, changedAt, correction);

    public Task<SiteGame> DeleteReviewAsync(int gameId, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        ChangeAsync(HttpMethod.Delete, gameId, "review", null, cancellationToken, changedAt, correction);

    public Task<SiteGame> SetHoursAsync(int gameId, int minutes, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        ChangeAsync(HttpMethod.Put, gameId, "hours", new HoursRequest(minutes), cancellationToken, changedAt, correction);

    public Task<SiteGame> SelectHoursAsync(int gameId, SitePlayTimeSource source, CancellationToken cancellationToken, DateTimeOffset? changedAt = null, TimeSpan? correction = null) =>
        ChangeAsync(HttpMethod.Put, gameId, "hours/source", new HoursSourceRequest(source.ToString().ToLowerInvariant()), cancellationToken, changedAt, correction);

    public async Task<SiteGame> ImportHoursAsync(int gameId, string fileName, byte[] content, CancellationToken cancellationToken)
    {
        var answer = await SendAsync<SiteGame>(HttpMethod.Post, $"/api/library/{gameId}/hours/import", File(fileName, content), UploadTimeLimit,
            CurrentKey(), Repeat.IfNeverSent, IsOf(gameId), cancellationToken);
        DatedBySite(gameId);
        return SiteDataRules.Clean(answer)!;
    }

    public async Task<SiteGame> ChooseSteamGameAsync(int gameId, int appId, CancellationToken cancellationToken)
    {
        var answer = await SendAsync<SiteGame>(
            HttpMethod.Put, $"/api/steam/games/{appId}/library/{gameId}", null, CurrentKey(), Repeat.Always, IsOf(gameId),
            cancellationToken);
        DatedBySite(gameId);
        return SiteDataRules.Clean(answer)!;
    }

    // The latest date that the site keeps of what this app sent, by game and column. The hours share one.
    private readonly ConcurrentDictionary<(int GameId, string Column), DateTimeOffset> _accepted = new();

    private static string Column(string what) => what.StartsWith("hours", StringComparison.Ordinal) ? "hours" : what;

    private void Accepted(int gameId, string column, DateTimeOffset date) =>
        _accepted.AddOrUpdate((gameId, column), date, (_, last) => last > date ? last : date);

    // The site dated it itself, when it answered.
    private void DatedBySite(int gameId) => Accepted(gameId, "hours", RoundedUp(LastDate));

    // The header Date has no fractions of a second.
    private static DateTimeOffset RoundedUp(DateTimeOffset date) =>
        new((date.UtcTicks / TimeSpan.TicksPerSecond + 1) * TimeSpan.TicksPerSecond, TimeSpan.Zero);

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

    /// <param name="stored">The correction known when the change was made, which is then the one used.</param>
    private async Task<SiteGame> ChangeAsync(
        HttpMethod method, int gameId, string what, object? body, CancellationToken cancellationToken, DateTimeOffset? changedAt,
        TimeSpan? stored)
    {
        // A change that waited needs the clock of the site before it says when it was made.
        if (changedAt is { } waited && stored is null)
        {
            await ClockAsync(waited, cancellationToken);
        }

        while (true)
        {
            var (correction, isFirst) = (stored ?? Correction, !HasAnswered);
            var at = DateTimeOffset.MinValue;
            var path = $"/api/library/{gameId}/{what}";
            if (changedAt is { } made)
            {
                at = (made + correction).ToUniversalTime();
                // Never earlier than what the site already has of this app, or it would take it for older.
                if (_accepted.TryGetValue((gameId, Column(what)), out var last) && last > at)
                {
                    at = last;
                }

                path += $"?changedAt={Uri.EscapeDataString(at.ToString("O", CultureInfo.InvariantCulture))}";
            }

            try
            {
                var answer = SiteDataRules.Clean(await SendAsync<SiteGame>(
                    method, path, body, CurrentKey(), Repeat.Always, IsOf(gameId), cancellationToken))!;
                if (changedAt is not null)
                {
                    // A date still to come is taken by the site for the time it arrived.
                    var arrived = RoundedUp(LastDate);
                    Accepted(gameId, Column(what), at < arrived ? at : arrived);
                }

                // The first answer can show that this PC is behind: the site took the change for older than it is.
                if (changedAt is null || stored is not null || !isFirst || Correction <= correction)
                {
                    return answer;
                }
            }
            // The refusal itself said that the clock of this PC is wrong.
            catch (ApiException exception) when (changedAt is not null && stored is null && exception.Code == LostChange.Outdated
                && correction != Correction)
            {
            }
            // A host in between said no, not the site: the change waits as after any failure of a server.
            catch (ApiException exception) when (exception.Kind == ApiFailure.Rejected && !exception.IsOfSite)
            {
                throw new ApiException(ApiFailure.Server, exception.Code, exception.RetryAfter, exception.Status, exception);
            }
        }
    }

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
