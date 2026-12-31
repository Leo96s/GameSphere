using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using GameSphere_desktop.Discovery;

using GameSphere_desktop.RocketLeague;
namespace GameSphere_desktop.Sync;

/// <summary>The requests to the server. Every failure is an <see cref="ApiException"/>.</summary>
/// <param name="handler">Must not follow redirects, as <see cref="HttpHandlers.ForServer"/>.</param>
/// <param name="key">The key of this PC for <paramref name="address"/>, or null when it is not linked.</param>
public sealed partial class GameSphereApi(HttpMessageHandler handler, ServerAddress address, Func<string?> key, TimeProvider clock)
{
    public const int MaxMatched = 20;
    public const int MaxImported = 50;
    private const int MaxAnswerBytes = 2 * 1024 * 1024;
    private const int MaxRepeats = 3;
    private const int MaxTextLength = 200;
    private const int MaxUrlLength = 500;
    private const int MaxCandidates = 5;
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan UploadTimeLimit = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(60);
    private readonly HttpClient _client = new(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };

    private enum Repeat
    {
        Always,
        /// <summary>Only when the server cannot have received the request.</summary>
        IfNeverSent,
        Never,
    }

    public ServerAddress Address => address;

    /// <param name="platform"><c>windows</c> or <c>linux</c>.</param>
    public Task<PairingStarted> StartPairingAsync(string name, string platform, CancellationToken cancellationToken) =>
        SendAsync<PairingStarted>(HttpMethod.Post, "/api/devices/pairings", new { name, platform }, null, Repeat.IfNeverSent,
            answer => IsText(answer.DeviceCode) && answer.UserCode is not null && UserCode().IsMatch(answer.UserCode)
                && answer.ExpiresInSeconds > 0,
            cancellationToken);

    /// <summary>Takes the key of an approved pairing. The server gives it once, so the caller decides when to ask again.</summary>
    public async Task<string> TakeTokenAsync(string deviceCode, CancellationToken cancellationToken) =>
        (await SendAsync<TokenAnswer>(HttpMethod.Post, "/api/devices/pairings/token", new { deviceCode }, null, Repeat.Never,
            answer => DeviceKey.IsValid(answer.Token), cancellationToken)).Token;

    public async Task<IReadOnlyList<MatchedGame>> MatchAsync(IReadOnlyList<GameToMatch> games, CancellationToken cancellationToken)
    {
        var answers = await SendAsync<List<MatchedGame>>(HttpMethod.Post, "/api/library/installed/match", new { games }, CurrentKey(),
            Repeat.Always, answer => answer.Count == games.Count && answer.All(IsValid), cancellationToken);
        return [.. answers.Select(Clean)];
    }

    public async Task<IReadOnlyList<ImportedGame>> ImportAsync(IReadOnlyList<GameToImport> games, CancellationToken cancellationToken) =>
        await SendAsync<List<ImportedGame>>(HttpMethod.Post, "/api/library/installed/import", new { games }, CurrentKey(), Repeat.Always,
            answer => answer.Count == games.Count && answer.All(game => game is { GameId: > 0 }), cancellationToken);

    /// <summary>The whole time of a session until now. Sending it again changes nothing.</summary>
    public Task<SessionAnswer> ReportSessionAsync(
        int gameId, Guid session, DateTimeOffset startedAt, int minutes, CancellationToken cancellationToken) =>
        SendAsync<SessionAnswer>(HttpMethod.Put, $"/api/library/{gameId}/sessions/{session}", new { startedAt, minutes }, CurrentKey(),
            Repeat.Always, answer => IsValid(answer.Unlocked) && answer.PlayTime?.Minutes is null or >= 0, cancellationToken);

    public Task<MatchAnswer> ReportMatchAsync(int gameId, MatchResult match, CancellationToken cancellationToken) =>
        SendAsync<MatchAnswer>(HttpMethod.Put, $"/api/library/{gameId}/matches/{match.Key}", match, CurrentKey(),
            Repeat.Always, answer => IsValid(answer.Unlocked), cancellationToken);

    /// <param name="fileName">Only the name, without folders.</param>
    public Task<UploadedSave> UploadSaveAsync(int gameId, string fileName, byte[] content, CancellationToken cancellationToken) =>
        PostSaveAsync(gameId, fileName, content, null, null, cancellationToken);

    /// <param name="modifiedAt">The date of the file, which proves what came after what.</param>
    public Task<UploadedSave> UploadSaveAsync(
        int gameId, string fileName, byte[] content, DateTimeOffset? modifiedAt, CancellationToken cancellationToken) =>
        PostSaveAsync(gameId, fileName, content, modifiedAt, null, cancellationToken);

    private Task<UploadedSave> PostSaveAsync(
        int gameId, string fileName, byte[] content, DateTimeOffset? modifiedAt, IProgress<double>? progress,
        CancellationToken cancellationToken) =>
        SendAsync<UploadedSave>(HttpMethod.Post, $"/api/library/{gameId}/saves", File(fileName, content, progress, modifiedAt),
            UploadTimeLimit, CurrentKey(), Repeat.IfNeverSent, answer => IsValid(answer.Unlocked), cancellationToken);

    /// <summary>The one file of a form, as the server reads it.</summary>
    private static Func<HttpContent?> File(string fileName, byte[] content, IProgress<double>? progress = null, DateTimeOffset? modifiedAt = null) => () =>
    {
        var file = new ProgressContent(content, progress);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        // A form refuses some characters that a file name can have.
        var form = new MultipartFormDataContent { { file, "file", OutboxSender.NameToSend(fileName) } };
        if (modifiedAt is { } date)
        {
            form.Add(new StringContent(date.ToString("O", CultureInfo.InvariantCulture)), "modifiedAt");
        }

        return form;
    };

    public Task<IReadOnlyList<ServerSave>> SavesAsync(int gameId, CancellationToken cancellationToken) =>
        ReadAsync<List<ServerSave>, IReadOnlyList<ServerSave>>(
            $"/api/library/{gameId}/saves", SiteDataRules.CleanSaves, cancellationToken);

    /// <summary>Asks if this PC is still linked.</summary>
    public async Task<LinkedPc> CheckAsync(CancellationToken cancellationToken)
    {
        var pc = await SendAsync<LinkedPc>(HttpMethod.Get, "/api/devices/current", null, CurrentKey(), Repeat.Always,
            answer => answer.Id > 0 && IsText(answer.Name), cancellationToken);
        return pc with { Account = SiteDataRules.Clean(pc.Account) };
    }

    public Task UnlinkAsync(CancellationToken cancellationToken) => UnlinkAsync(key(), cancellationToken);

    /// <summary>Unlinks the PC of a key that could not be saved.</summary>
    internal async Task UnlinkAsync(string? unlinked, CancellationToken cancellationToken)
    {
        try
        {
            await SendAsync(HttpMethod.Delete, "/api/devices/current", null, Usable(unlinked), Repeat.Always, cancellationToken);
        }
        catch (ApiException exception) when (exception.Kind == ApiFailure.Unauthorized)
        {
            // It was already unlinked, which is what was wanted.
        }
    }

    private string CurrentKey() => Usable(key());

    private static string Usable(string? found) => DeviceKey.IsValid(found) ? found : throw new ApiException(ApiFailure.Unauthorized);

    private Task<T> SendAsync<T>(
        HttpMethod method, string path, object? body, string? usedKey, Repeat repeat, Func<T, bool> isValid, CancellationToken cancellationToken)
        where T : class =>
        SendAsync(method, path, Json(body), TimeLimit, usedKey, repeat, isValid, cancellationToken);

    private async Task<T> SendAsync<T>(
        HttpMethod method, string path, Func<HttpContent?> body, TimeSpan timeLimit, string? usedKey, Repeat repeat, Func<T, bool> isValid,
        CancellationToken cancellationToken)
        where T : class
    {
        var content = await SendAsync(method, path, body, timeLimit, usedKey, repeat, cancellationToken);
        try
        {
            return JsonSerializer.Deserialize<T>(content, JsonSerializerOptions.Web) is { } answer && isValid(answer)
                ? answer
                : throw new ApiException(ApiFailure.Server);
        }
        catch (JsonException exception)
        {
            throw new ApiException(ApiFailure.Server, innerException: exception);
        }
    }

    private Task<byte[]> SendAsync(
        HttpMethod method, string path, object? body, string? usedKey, Repeat repeat, CancellationToken cancellationToken) =>
        SendAsync(method, path, Json(body), TimeLimit, usedKey, repeat, cancellationToken);

    private static Func<HttpContent?> Json(object? body) =>
        () => body is null ? null : JsonContent.Create(body, options: JsonSerializerOptions.Web);

    private async Task<byte[]> SendAsync(
        HttpMethod method, string path, Func<HttpContent?> body, TimeSpan timeLimit, string? usedKey, Repeat repeat,
        CancellationToken cancellationToken)
    {
        for (var repeats = 0; ; repeats++)
        {
            TimeSpan wait;
            try
            {
                return await SendOnceAsync(method, path, body(), timeLimit, usedKey, cancellationToken);
            }
            catch (ApiException exception) when (repeats < MaxRepeats && CanRepeat(exception, repeat))
            {
                wait = exception.RetryAfter ?? TimeSpan.FromSeconds(1 << repeats);
            }

            await Task.Delay(wait < LongestWait ? wait : LongestWait, clock, cancellationToken);
        }
    }

    private static bool CanRepeat(ApiException exception, Repeat repeat) => repeat switch
    {
        Repeat.Always => exception.Kind == ApiFailure.Offline || exception.Status is 429 or 502 or 503 or 504,
        Repeat.IfNeverSent => exception.NeverSent,
        _ => false,
    };

    private async Task<byte[]> SendOnceAsync(
        HttpMethod method, string path, HttpContent? body, TimeSpan timeLimit, string? usedKey, CancellationToken cancellationToken)
    {
        using var limit = new CancellationTokenSource(timeLimit, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
        using var request = new HttpRequestMessage(method, new Uri(address.Uri, path));
        request.Content = body;
        if (usedKey is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Device", usedKey);
        }

        try
        {
            using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, either.Token);
            await response.Content.LoadIntoBufferAsync(AnswerLimit(path), either.Token);
            var content = await response.Content.ReadAsByteArrayAsync(either.Token);
            return response.IsSuccessStatusCode ? content : throw ToFailure(response, content);
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
        {
            throw new ApiException(ApiFailure.Server, innerException: exception);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new ApiException(ApiFailure.Offline, innerException: exception)
            {
                NeverSent = exception is HttpRequestException
                {
                    HttpRequestError: HttpRequestError.ConnectionError or HttpRequestError.NameResolutionError
                        or HttpRequestError.SecureConnectionError or HttpRequestError.ProxyTunnelError,
                },
            };
        }
    }

    private ApiException ToFailure(HttpResponseMessage response, byte[] content)
    {
        var code = ReadCode(content);
        var kind = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => ApiFailure.Unauthorized,
            // The PC was unlinked between the check of the key and the answer.
            HttpStatusCode.NotFound when code == "device_not_found" => ApiFailure.Unauthorized,
            HttpStatusCode.TooManyRequests => ApiFailure.Limited,
            >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError => ApiFailure.Rejected,
            _ => ApiFailure.Server,
        };
        var wait = response.Headers.RetryAfter is { } header ? header.Delta ?? header.Date - clock.GetUtcNow() : null;
        return new ApiException(kind, code, wait < TimeSpan.Zero ? TimeSpan.Zero : wait, (int)response.StatusCode);
    }

    /// <summary>The code of an error. A proxy can answer without one.</summary>
    private static string? ReadCode(byte[] content)
    {
        try
        {
            var code = JsonSerializer.Deserialize<ErrorAnswer>(content, JsonSerializerOptions.Web)?.Code;
            return code is not null && ErrorCode().IsMatch(code) ? code : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static MatchedGame Clean(MatchedGame game) => game with
    {
        Match = Clean(game.Match),
        Candidates = [.. game.Candidates.Select(Clean).OfType<CatalogMatch>()],
    };

    /// <summary>Null when the title has nothing to show, because nobody could choose it.</summary>
    private static CatalogMatch? Clean(CatalogMatch? match) =>
        GameTitle.Clean(match?.Title) is { } title ? match! with { Title = title } : null;

    // The answer is not trusted: what the types say cannot be null still can.
    private static bool IsValid(MatchedGame? game) =>
        game is { GameId: null or > 0, Candidates: { Count: <= MaxCandidates } candidates }
        && (game.Match is null || IsValid(game.Match)) && candidates.All(IsValid);

    private static bool IsValid(CatalogMatch? match) =>
        match is { CatalogId: > 0, Title.Length: > 0 and <= MaxTextLength, ReleaseYear: null or (> 0 and < 10000) }
        && (match.CoverUrl is null || match.CoverUrl.Length <= MaxUrlLength);

    private static bool IsValid(IReadOnlyList<UnlockedAchievement>? unlocked) =>
        unlocked is not null && unlocked.All(found => found is { Id: > 0, Xp: >= 0 });

    private static bool IsText(string? text) => text is { Length: > 0 and <= MaxTextLength } && !text.Any(char.IsControl);

    [GeneratedRegex(@"\A[BCDFGHJKLMNPQRSTVWXZ]{4}-[BCDFGHJKLMNPQRSTVWXZ]{4}\z")]
    private static partial Regex UserCode();

    [GeneratedRegex(@"\A[a-z_]{1,60}\z")]
    private static partial Regex ErrorCode();

    private sealed record TokenAnswer(string Token)
    {
        public override string ToString() => nameof(TokenAnswer);
    }

    private sealed record ErrorAnswer(string? Code);
}
