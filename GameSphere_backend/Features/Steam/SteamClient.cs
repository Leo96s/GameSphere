using System.Text.Json;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Steam;

/// <summary>Steam failed or did not answer in time.</summary>
public sealed class SteamUnavailableException(string message, Exception? cause = null) : Exception(message, cause);

/// <summary>Talks to Steam. Any problem becomes a <see cref="SteamUnavailableException"/>.</summary>
public sealed class SteamClient(IHttpClientFactory clients, IOptions<SteamOptions> options)
{
    public const string HttpClientName = "steam";
    public const string LoginAddress = "https://steamcommunity.com/openid/login";
    private const string GamesAddress = "https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/";
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(8);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Asks Steam if it wrote this answer. Steam says yes only once for each answer.</summary>
    public Task<bool> ConfirmLoginAsync(IReadOnlyDictionary<string, string> answer, CancellationToken cancellationToken) =>
        SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, LoginAddress)
            {
                Content = new FormUrlEncodedContent(answer.Where(field => field.Key != "openid.mode").Append(new("openid.mode", "check_authentication"))),
            },
            async (content, token) => (await content.ReadAsStringAsync(token)).Split('\n').Contains("is_valid:true"),
            cancellationToken);

    /// <summary>The games of an account, or null when its profile hides them.</summary>
    public Task<IReadOnlyList<SteamGame>?> ListGamesAsync(string steamId, CancellationToken cancellationToken) =>
        SendAsync(
            () =>
            {
                var request = new HttpRequestMessage(HttpMethod.Get, $"{GamesAddress}?steamid={steamId}&include_appinfo=true&include_played_free_games=true");
                // In a header and not in the address, because addresses end up in logs.
                request.Headers.Add("x-webapi-key", options.Value.ApiKey);
                return request;
            },
            async (content, token) =>
            {
                var answer = await content.ReadFromJsonAsync<Answer>(Json, token);
                return answer?.Response is not { GameCount: not null } response
                    ? null
                    : (IReadOnlyList<SteamGame>?)(response.Games ?? [])
                        .Where(game => !string.IsNullOrWhiteSpace(game.Name))
                        .Select(game => new SteamGame(game.Appid, game.Name!, (int)Math.Clamp(game.PlaytimeForever, 0, Library.PlayTimeRecord.MaxMinutes)))
                        .ToList();
            },
            cancellationToken);

    private async Task<T> SendAsync<T>(
        Func<HttpRequestMessage> create, Func<HttpContent, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeLimit);
        try
        {
            using var client = clients.CreateClient(HttpClientName);
            using var request = create();
            using var response = await client.SendAsync(request, limit.Token);
            response.EnsureSuccessStatusCode();
            return await read(response.Content, limit.Token);
        }
        catch (Exception exception) when (exception is HttpRequestException or JsonException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            throw new SteamUnavailableException("Steam did not give a usable answer.", exception);
        }
    }

    private sealed record Answer(AnswerContent? Response);

    private sealed record AnswerContent(int? GameCount, List<AnswerGame>? Games);

    private sealed record AnswerGame(int Appid, string? Name, long PlaytimeForever);
}
