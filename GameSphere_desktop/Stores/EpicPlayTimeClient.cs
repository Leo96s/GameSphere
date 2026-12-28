using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

namespace GameSphere_desktop.Stores;

/// <summary>Epic did not give the hours. Holds nothing of what was sent.</summary>
public sealed class EpicException(bool isExpired) : Exception(isExpired ? "The Epic session is not valid." : "Epic did not answer.")
{
    /// <summary>Heroic has to renew the session. Otherwise Epic is unavailable.</summary>
    public bool IsExpired { get; } = isExpired;
}

/// <summary>
/// Asks Epic for the time of each game of an account, as its launcher does. It is not an official access, so all that
/// depends on it is here.
/// </summary>
/// <param name="handler">Must not follow redirects or keep cookies, as <see cref="Sync.HttpHandlers.ForEpic"/>.</param>
public sealed class EpicPlayTimeClient(HttpMessageHandler handler, TimeProvider clock)
{
    private const string Address = "https://library-service.live.use1a.on.epicgames.com/library/api/public/playtime/account/";
    private const int MaxAnswerBytes = 2 * 1024 * 1024;
    private const int MaxGames = 10_000;
    private const int MaxNameLength = 200;
    private const int MaxSeconds = 6_000_000 * 60;
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(15);
    private readonly HttpClient _client = new(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };

    /// <returns>Whole minutes, by the number with which Epic knows each game.</returns>
    /// <exception cref="EpicException">There is no answer that can be used.</exception>
    public async Task<IReadOnlyDictionary<string, int>> ReadAsync(HeroicLogin login, CancellationToken cancellationToken)
    {
        for (var isRepeat = false; ; isRepeat = true)
        {
            using var limit = new CancellationTokenSource(TimeLimit, clock);
            using var either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Get, $"{Address}{login.AccountId}/all");
            request.Headers.Authorization = new AuthenticationHeaderValue("bearer", login.Token);
            try
            {
                using var response = await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, either.Token);
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    throw new EpicException(isExpired: true);
                }

                if (response.IsSuccessStatusCode)
                {
                    await response.Content.LoadIntoBufferAsync(MaxAnswerBytes, either.Token);
                    return Parse(await response.Content.ReadAsByteArrayAsync(either.Token));
                }

                if (response.StatusCode < HttpStatusCode.InternalServerError || isRepeat)
                {
                    throw new EpicException(isExpired: false);
                }
            }
            catch (HttpRequestException exception) when (exception.HttpRequestError == HttpRequestError.ConfigurationLimitExceeded)
            {
                throw new EpicException(isExpired: false);
            }
            catch (Exception exception) when (exception is HttpRequestException or IOException
                || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                if (isRepeat)
                {
                    // Not kept inside, so that nothing of the request can reach a log.
                    throw new EpicException(isExpired: false);
                }
            }
        }
    }

    private static IReadOnlyDictionary<string, int> Parse(byte[] content)
    {
        try
        {
            using var document = JsonDocument.Parse(content);
            var games = document.RootElement;
            if (games.ValueKind != JsonValueKind.Array || games.GetArrayLength() > MaxGames)
            {
                throw new EpicException(isExpired: false);
            }

            var minutes = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var game in games.EnumerateArray())
            {
                if (game.ValueKind != JsonValueKind.Object
                    || !game.TryGetProperty("artifactId", out var id) || id.ValueKind != JsonValueKind.String
                    || id.GetString() is not { Length: > 0 and <= MaxNameLength } name
                    || !game.TryGetProperty("totalTime", out var time) || time.ValueKind != JsonValueKind.Number
                    || !time.TryGetDouble(out var seconds) || seconds is not (>= 0 and <= MaxSeconds))
                {
                    throw new EpicException(isExpired: false);
                }

                minutes[name] = Math.Max((int)(seconds / 60), minutes.GetValueOrDefault(name));
            }

            return minutes;
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new EpicException(isExpired: false);
        }
    }
}
