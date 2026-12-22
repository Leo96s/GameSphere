using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using GameSphere_backend.Features.Achievements;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Catalog;

/// <summary>
/// Talks to IGDB with one application token for the whole site, and never sends anything about the user.
/// Any problem becomes a <see cref="CatalogUnavailableException"/>.
/// </summary>
public sealed class IgdbClient(IHttpClientFactory clients, IOptions<CatalogOptions> options, TimeProvider clock) : IDisposable
{
    public const string HttpClientName = "igdb";
    public const int MaxGamesPerRequest = 500;
    private const int SearchResults = 10;
    // IGDB can put bundles and expansions before the game itself, so more results are read than shown.
    private const int SearchCandidates = 50;
    private const string Fields = "fields name,summary,first_release_date,genres.name,themes.name,cover.image_id,game_modes.slug,dlcs.name,expansions.name,"
        + "genres.slug,themes.slug,player_perspectives.slug,collections,involved_companies.developer,involved_companies.company.country,total_rating,total_rating_count;";
    private static readonly Uri TokenAddress = new("https://id.twitch.tv/oauth2/token");
    private static readonly Uri GamesAddress = new("https://api.igdb.com/v4/games");
    private static readonly Uri ExternalGamesAddress = new("https://api.igdb.com/v4/external_games");
    private static readonly Uri TimesAddress = new("https://api.igdb.com/v4/game_time_to_beats");
    private const int SteamSource = 1;
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan TokenMargin = TimeSpan.FromHours(1);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    // IGDB accepts 4 requests per second.
    private readonly SlidingWindowRateLimiter _limiter = new(new SlidingWindowRateLimiterOptions
    {
        PermitLimit = 4,
        Window = TimeSpan.FromSeconds(1),
        SegmentsPerWindow = 4,
        QueueLimit = 20,
    });

    private readonly SemaphoreSlim _tokenLock = new(1, 1);
    private Token? _token;

    /// <summary>Finds games by title. The ones with exactly that title come first.</summary>
    public async Task<IReadOnlyList<CatalogGameDetails>> SearchAsync(string title, CancellationToken cancellationToken)
    {
        // The title goes inside quotes, so it cannot have the characters that end or escape them.
        var text = new string(title.Select(character => character is '"' or '\\' || char.IsControl(character) ? ' ' : character).ToArray());
        var games = await QueryAsync($"search \"{text.Trim()}\"; {Fields} where version_parent = null; limit {SearchCandidates};", cancellationToken);
        var name = GameKeys.Simplify(title);
        return games.OrderByDescending(game => GameKeys.Simplify(game.Title) == name).Take(SearchResults).ToList();
    }

    public Task<IReadOnlyList<CatalogGameDetails>> FindAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken) =>
        QueryAsync($"{Fields} where id = ({string.Join(',', ids)}); limit {MaxGamesPerRequest};", cancellationToken);

    /// <summary>Finds games by their Steam number. The ones that IGDB does not know are missing from the answer.</summary>
    public async Task<IReadOnlyDictionary<int, CatalogGameDetails>> FindBySteamIdAsync(IReadOnlyCollection<int> steamIds, CancellationToken cancellationToken)
    {
        var fields = string.Join(',', Fields["fields ".Length..^1].Split(',').Select(field => $"game.{field}"));
        var ids = string.Join(',', steamIds.Select(id => $"\"{id}\""));
        var links = await QueryAsync<IgdbExternalGame>(
            ExternalGamesAddress,
            $"fields uid,{fields}; where external_game_source = {SteamSource} & uid = ({ids}); limit {MaxGamesPerRequest};",
            cancellationToken);
        var games = new Dictionary<int, CatalogGameDetails>();
        foreach (var link in links)
        {
            if (int.TryParse(link.Uid, out var steamId) && link.Game?.ToDetails() is { } details)
            {
                games.TryAdd(steamId, details);
            }
        }

        return games;
    }

    /// <summary>How long games take. The ones without this information are missing from the answer.</summary>
    public async Task<IReadOnlyDictionary<int, GameTimes>> FindTimesAsync(IReadOnlyCollection<int> ids, CancellationToken cancellationToken)
    {
        var times = new Dictionary<int, GameTimes>();
        foreach (var part in ids.Chunk(MaxGamesPerRequest))
        {
            var query = $"fields game_id,hastily,normally,completely; where game_id = ({string.Join(',', part)}); limit {MaxGamesPerRequest};";
            foreach (var item in await QueryAsync<IgdbTimes>(TimesAddress, query, cancellationToken))
            {
                times.TryAdd(item.GameId, GameTimes.From(item.Hastily, item.Normally, item.Completely));
            }
        }

        return times;
    }

    public void Dispose()
    {
        _limiter.Dispose();
        _tokenLock.Dispose();
    }

    private async Task<IReadOnlyList<CatalogGameDetails>> QueryAsync(string query, CancellationToken cancellationToken) =>
        (await QueryAsync<IgdbGame>(GamesAddress, query, cancellationToken)).Select(game => game.ToDetails()).OfType<CatalogGameDetails>().ToList();

    private async Task<List<T>> QueryAsync<T>(Uri address, string query, CancellationToken cancellationToken)
    {
        if (!options.Value.IsEnabled)
        {
            throw new CatalogUnavailableException("The catalogue has no credentials.");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeLimit);
        try
        {
            using var client = clients.CreateClient(HttpClientName);
            using var response = await SendAsync(client, address, query, limit.Token);
            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<List<T>>(Json, limit.Token) ?? [];
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new CatalogUnavailableException("The catalogue did not give a usable answer.", exception);
        }
    }

    /// <summary>Sends the query and, if the token was refused before its time, tries once with a new one.</summary>
    private async Task<HttpResponseMessage> SendAsync(HttpClient client, Uri address, string query, CancellationToken cancellationToken)
    {
        var token = await GetTokenAsync(client, refused: null, cancellationToken);
        var response = await SendOnceAsync(client, address, query, token, cancellationToken);
        if (response.StatusCode != HttpStatusCode.Unauthorized)
        {
            return response;
        }

        response.Dispose();
        return await SendOnceAsync(client, address, query, await GetTokenAsync(client, refused: token, cancellationToken), cancellationToken);
    }

    private async Task<HttpResponseMessage> SendOnceAsync(HttpClient client, Uri address, string query, Token token, CancellationToken cancellationToken)
    {
        using var permit = await _limiter.AcquireAsync(1, cancellationToken);
        if (!permit.IsAcquired)
        {
            throw new CatalogUnavailableException("Too many requests are waiting for the catalogue.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, address) { Content = new StringContent(query, Encoding.UTF8, "text/plain") };
        request.Headers.Add("Client-ID", options.Value.ClientId);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
        return await client.SendAsync(request, cancellationToken);
    }

    private async Task<Token> GetTokenAsync(HttpClient client, Token? refused, CancellationToken cancellationToken)
    {
        await _tokenLock.WaitAsync(cancellationToken);
        try
        {
            if (_token is { } current && current != refused && current.RenewAt > clock.GetUtcNow())
            {
                return current;
            }

            // In the body and not in the address, because addresses end up in logs.
            using var form = new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = options.Value.ClientId,
                ["client_secret"] = options.Value.ClientSecret,
                ["grant_type"] = "client_credentials",
            });
            using var response = await client.PostAsync(TokenAddress, form, cancellationToken);
            response.EnsureSuccessStatusCode();
            var answer = await response.Content.ReadFromJsonAsync<TokenAnswer>(Json, cancellationToken);
            if (string.IsNullOrWhiteSpace(answer?.AccessToken))
            {
                throw new CatalogUnavailableException("The catalogue login gave no token.");
            }

            return _token = new Token(answer.AccessToken, clock.GetUtcNow().AddSeconds(answer.ExpiresIn) - TokenMargin);
        }
        finally
        {
            _tokenLock.Release();
        }
    }

    private sealed record IgdbTimes(int GameId, long? Hastily, long? Normally, long? Completely);

    private sealed record IgdbExternalGame(string? Uid, IgdbGame? Game);

    private sealed record Token(string Value, DateTimeOffset RenewAt);

    private sealed record TokenAnswer(string? AccessToken, int ExpiresIn);
}
