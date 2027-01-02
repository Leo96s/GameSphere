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
public sealed partial class GameSphereApi(HttpMessageHandler handler, ServerAddress address, Func<string?> key, TimeProvider clock,
    ServerWake? wake = null)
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

    // How far the clock of the server is from that of this PC, when it is more than this.
    private static readonly TimeSpan ClockTolerance = TimeSpan.FromSeconds(10);
    private long _correction;
    private long _lastDate;
    private volatile bool _hasAnswered;

    /// <summary>Added to the time of a change, so that a wrong clock does not decide which one is newer.</summary>
    private TimeSpan Correction => new(Interlocked.Read(ref _correction));

    /// <summary>The server answered something, so its clock is known.</summary>
    private bool HasAnswered => _hasAnswered;

    /// <summary>The correction of now, or null while the server has said no time.</summary>
    internal TimeSpan? KnownCorrection => HasAnswered ? Correction : null;

    // The date of the last answer that had one.
    private DateTimeOffset LastDate => Interlocked.Read(ref _lastDate) is var ticks and > 0
        ? new DateTimeOffset(ticks, TimeSpan.Zero)
        : clock.GetUtcNow() + Correction;

    // Under this, a correction that was in use is dropped. Apart from the other, so that it does not come and go.
    private static readonly TimeSpan ClockRight = TimeSpan.FromSeconds(3);

    /// <summary>
    /// The correction for what was done at <paramref name="at"/>. When it is not of just now and the server has said
    /// nothing yet, the server is asked first.
    /// </summary>
    internal async Task<TimeSpan> ClockAsync(DateTimeOffset at, CancellationToken cancellationToken)
    {
        if (!HasAnswered && clock.GetUtcNow() - at > ClockTolerance)
        {
            try
            {
                await CheckAsync(cancellationToken);
            }
            catch (ApiException exception) when (exception.Kind is ApiFailure.Server or ApiFailure.Rejected)
            {
                // Whatever it was, its time came with it.
            }
        }

        return Correction;
    }

    private void ReadClock(HttpResponseMessage response)
    {
        _hasAnswered = true;
        if (response.Headers.Date is not { } date)
        {
            return;
        }

        Interlocked.Exchange(ref _lastDate, date.UtcTicks);
        var offset = date - clock.GetUtcNow();
        if (offset.Duration() < (Correction == TimeSpan.Zero ? ClockTolerance : ClockRight))
        {
            Interlocked.Exchange(ref _correction, 0);
        }
        // Kept while it still serves, so that a change sent again says the same time.
        else if ((offset - Correction).Duration() > ClockTolerance)
        {
            Interlocked.Exchange(ref _correction, offset.Ticks);
        }
    }

    /// <param name="platform"><c>windows</c> or <c>linux</c>.</param>
    public Task<PairingStarted> StartPairingAsync(string name, string platform, CancellationToken cancellationToken) =>
        SendAsync<PairingStarted>(HttpMethod.Post, "/api/devices/pairings", new PairingRequest(name, platform), null, Repeat.IfNeverSent,
            answer => IsText(answer.DeviceCode) && answer.UserCode is not null && UserCode().IsMatch(answer.UserCode)
                && answer.ExpiresInSeconds > 0,
            cancellationToken);

    /// <summary>Takes the key of an approved pairing. The server gives it once, so the caller decides when to ask again.</summary>
    public async Task<string> TakeTokenAsync(string deviceCode, CancellationToken cancellationToken) =>
        (await SendAsync<TokenAnswer>(HttpMethod.Post, "/api/devices/pairings/token", new TokenRequest(deviceCode), null, Repeat.Never,
            answer => DeviceKey.IsValid(answer.Token), cancellationToken)).Token;

    public async Task<IReadOnlyList<MatchedGame>> MatchAsync(IReadOnlyList<GameToMatch> games, CancellationToken cancellationToken)
    {
        var answers = await SendAsync<List<MatchedGame>>(HttpMethod.Post, "/api/library/installed/match", new MatchRequest(games), CurrentKey(),
            Repeat.Always, answer => answer.Count == games.Count && answer.All(IsValid), cancellationToken);
        return [.. answers.Select(Clean)];
    }

    public async Task<IReadOnlyList<ImportedGame>> ImportAsync(IReadOnlyList<GameToImport> games, CancellationToken cancellationToken) =>
        await SendAsync<List<ImportedGame>>(HttpMethod.Post, "/api/library/installed/import", new ImportRequest(games), CurrentKey(), Repeat.Always,
            answer => answer.Count == games.Count && answer.All(game => game is { GameId: > 0 }), cancellationToken);

    /// <summary>The whole time of a session until now. Sending it again changes nothing.</summary>
    public Task<SessionAnswer> ReportSessionAsync(
        int gameId, Guid session, DateTimeOffset startedAt, int minutes, CancellationToken cancellationToken) =>
        SendAsync<SessionAnswer>(HttpMethod.Put, $"/api/library/{gameId}/sessions/{session}", new SessionRequest(startedAt, minutes), CurrentKey(),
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
            return JsonSerializer.Deserialize(content, WebJson.Of<T>()) is { } answer && isValid(answer)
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
        () => body is null ? null : JsonContent.Create(body, WebJson.Of(body.GetType()));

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
            catch (ApiException exception) when (repeats < MaxRepeats && CanRepeat(exception, repeat) && !IsLeftToWake(exception))
            {
                wait = exception.RetryAfter ?? TimeSpan.FromSeconds(1 << repeats);
            }

            await Task.Delay(wait < LongestWait ? wait : LongestWait, clock, cancellationToken);
        }
    }

    // While the server wakes, only ServerWake asks: these requests fail at once.
    private bool IsLeftToWake(ApiException exception) => wake is { IsWaking: true } && FoundNoServer(exception);

    // An error with a code is of the server itself, which is then awake.
    internal static bool FoundNoServer(ApiException exception) =>
        exception.Kind == ApiFailure.Offline || exception is { Status: 502 or 503 or 504, Code: null };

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
            ReadClock(response);
            await response.Content.LoadIntoBufferAsync(AnswerLimit(path), either.Token);
            var content = await response.Content.ReadAsByteArrayAsync(either.Token);
            var failure = response.IsSuccessStatusCode ? null : ToFailure(response, content);
            if (failure is not null && FoundNoServer(failure))
            {
                wake?.Failed(Named(method, path));
            }
            else
            {
                wake?.Answered(Named(method, path));
            }

            return failure is null ? content : throw failure;
        }
        catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
        {
            throw new ApiException(ApiFailure.Server, innerException: exception);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            // A big file can take too long with the server awake.
            if (!(timeLimit == UploadTimeLimit && limit.IsCancellationRequested))
            {
                wake?.Failed(Named(method, path));
            }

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

    private static string Named(HttpMethod method, string path) => $"{method} {path.Split('?')[0]}";

    private ApiException ToFailure(HttpResponseMessage response, byte[] content)
    {
        var error = ReadError(content);
        var code = error?.Code is { } said && ErrorCode().IsMatch(said) ? said : null;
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
        return new ApiException(kind, code, wait < TimeSpan.Zero ? TimeSpan.Zero : wait, (int)response.StatusCode)
        {
            // A refusal of a change that the site gives, or its answer to a request that it does not accept.
            IsOfSite = code is "game_not_found" or LostChange.Outdated or "hours_source_missing"
                || (response.StatusCode == HttpStatusCode.BadRequest && code is null && error?.Message is not null),
        };
    }

    /// <summary>What an error says. A proxy can answer without any of it.</summary>
    private static ErrorAnswer? ReadError(byte[] content)
    {
        try
        {
            return JsonSerializer.Deserialize(content, WebJson.Default.ErrorAnswer);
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

    // The bodies that are sent. Internal, as the answers, so that their JSON code can be generated.
    internal sealed record PairingRequest(string Name, string Platform);

    internal sealed record TokenRequest(string DeviceCode)
    {
        public override string ToString() => nameof(TokenRequest);
    }

    internal sealed record MatchRequest(IReadOnlyList<GameToMatch> Games);

    internal sealed record ImportRequest(IReadOnlyList<GameToImport> Games);

    internal sealed record SessionRequest(DateTimeOffset StartedAt, int Minutes);

    internal sealed record TokenAnswer(string Token)
    {
        public override string ToString() => nameof(TokenAnswer);
    }

    internal sealed record ErrorAnswer(string? Code, string? Message = null);
}
