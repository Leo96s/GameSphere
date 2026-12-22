using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Steam;

/// <summary>Steam failed or did not answer in time.</summary>
public sealed class SteamUnavailableException(string message, Exception? cause = null) : Exception(message, cause);

/// <summary>Talks to Steam. Any problem becomes a <see cref="SteamUnavailableException"/>.</summary>
public sealed partial class SteamClient(IHttpClientFactory clients, IOptions<SteamOptions> options)
{
    public const string HttpClientName = "steam";
    public const string LoginAddress = "https://steamcommunity.com/openid/login";
    private const string GamesAddress = "https://api.steampowered.com/IPlayerService/GetOwnedGames/v1/";
    private const string StatsAddress = "https://api.steampowered.com/ISteamUserStats/";
    // Some games have thousands of achievements.
    private const int MaxAchievements = 5000;
    private static readonly TimeSpan TimeLimit = TimeSpan.FromSeconds(8);
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Asks Steam if it wrote this answer. Steam says yes only once for each answer.</summary>
    public Task<bool> ConfirmLoginAsync(IReadOnlyDictionary<string, string> answer, CancellationToken cancellationToken) =>
        SendAsync(
            () => new HttpRequestMessage(HttpMethod.Post, LoginAddress)
            {
                Content = new FormUrlEncodedContent(answer.Where(field => field.Key != "openid.mode").Append(new("openid.mode", "check_authentication"))),
            },
            async (response, token) => (await response.Content.ReadAsStringAsync(token)).Split('\n').Contains("is_valid:true"),
            cancellationToken);

    /// <summary>The games of an account, or null when its profile hides them.</summary>
    public Task<IReadOnlyList<SteamGame>?> ListGamesAsync(string steamId, CancellationToken cancellationToken) =>
        SendAsync(
            () => Get($"{GamesAddress}?steamid={steamId}&include_appinfo=true&include_played_free_games=true"),
            async (response, token) =>
            {
                var answer = await response.Content.ReadFromJsonAsync<Answer>(Json, token);
                return answer?.Response is not { GameCount: not null } owned
                    ? null
                    : (IReadOnlyList<SteamGame>?)(owned.Games ?? [])
                        .Where(game => !string.IsNullOrWhiteSpace(game.Name))
                        .Select(game => new SteamGame(game.Appid, game.Name!, (int)Math.Clamp(game.PlaytimeForever, 0, Library.PlayTimeRecord.MaxMinutes)))
                        .ToList();
            },
            cancellationToken);

    /// <summary>The achievements of a game in one language ("portuguese" or "english"). Empty when it has none.</summary>
    public Task<IReadOnlyList<SteamSchemaAchievement>> GetSchemaAsync(int appId, string language, CancellationToken cancellationToken) =>
        SendAsync(
            () => Get($"{StatsAddress}GetSchemaForGame/v2/?appid={appId}&l={language}"),
            async (response, token) =>
            {
                var answer = await response.Content.ReadFromJsonAsync<SchemaAnswer>(token);
                if (answer?.Game is not { } game)
                {
                    throw new JsonException("The answer has no game.");
                }

                return (IReadOnlyList<SteamSchemaAchievement>)(game.AvailableGameStats?.Achievements ?? [])
                    .Where(achievement => IsApiName(achievement?.Name))
                    .DistinctBy(achievement => achievement!.Name)
                    .Take(MaxAchievements)
                    .Select(achievement => new SteamSchemaAchievement(
                        achievement!.Name!,
                        Clean(achievement.DisplayName, SteamAchievement.MaxNameLength),
                        Clean(achievement.Description, SteamAchievement.MaxDescriptionLength),
                        achievement.Hidden == 1,
                        IconOf(achievement.Icon),
                        IconOf(achievement.Icongray)))
                    .ToList();
            },
            cancellationToken);

    /// <summary>The percentage of players that have each achievement. Those without a usable one are not there.</summary>
    public Task<IReadOnlyDictionary<string, double>> GetPercentagesAsync(int appId, CancellationToken cancellationToken) =>
        SendAsync(
            () => Get($"{StatsAddress}GetGlobalAchievementPercentagesForApp/v2/?gameid={appId}"),
            async (response, token) =>
            {
                var percentages = new Dictionary<string, double>(StringComparer.Ordinal);
                // Steam answers 403 for a game without achievements.
                if (response.StatusCode == HttpStatusCode.Forbidden)
                {
                    return (IReadOnlyDictionary<string, double>)percentages;
                }

                var answer = await response.Content.ReadFromJsonAsync<PercentagesAnswer>(token);
                foreach (var achievement in answer?.Achievementpercentages?.Achievements ?? [])
                {
                    if (IsApiName(achievement?.Name) && PercentOf(achievement!.Percent) is { } percent)
                    {
                        percentages.TryAdd(achievement.Name!, percent);
                    }
                }

                return percentages;
            },
            cancellationToken,
            HttpStatusCode.Forbidden);

    /// <summary>What an account has in a game, or null when its profile is private.</summary>
    public Task<IReadOnlyList<SteamUnlock>?> GetUnlockedAsync(string steamId, int appId, CancellationToken cancellationToken) =>
        SendAsync(
            () => Get($"{StatsAddress}GetPlayerAchievements/v1/?steamid={steamId}&appid={appId}"),
            async (response, token) =>
            {
                var stats = (await response.Content.ReadFromJsonAsync<PlayerAnswer>(token))?.Playerstats;
                if (!response.IsSuccessStatusCode)
                {
                    // Steam uses these statuses for other problems too, so the reason is what counts.
                    if (stats?.Error?.Contains("no stats", StringComparison.OrdinalIgnoreCase) == true)
                    {
                        return (IReadOnlyList<SteamUnlock>?)[];
                    }

                    return stats?.Error?.Contains("not public", StringComparison.OrdinalIgnoreCase) == true
                        ? null
                        : throw new HttpRequestException("Steam refused the request.", null, response.StatusCode);
                }

                if (stats is not { Success: true })
                {
                    throw new JsonException("The answer has no achievements of the player.");
                }

                return (stats.Achievements ?? [])
                    .Where(achievement => achievement is { Achieved: 1 } && IsApiName(achievement.Apiname))
                    .DistinctBy(achievement => achievement!.Apiname)
                    .Take(MaxAchievements)
                    .Select(achievement => new SteamUnlock(achievement!.Apiname!, achievement.Unlocktime))
                    .ToList();
            },
            cancellationToken,
            HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);

    private HttpRequestMessage Get(string address)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, address);
        // In a header and not in the address, because addresses end up in logs.
        request.Headers.Add("x-webapi-key", options.Value.ApiKey);
        return request;
    }

    private static bool IsApiName(string? name) =>
        !string.IsNullOrEmpty(name) && name.Length <= SteamAchievement.MaxApiNameLength && !name.Contains('\0');

    private static string? Clean(string? text, int maxLength)
    {
        var clean = text?.Replace("\0", string.Empty).Trim();
        if (string.IsNullOrEmpty(clean))
        {
            return null;
        }

        // Half of a surrogate pair is not a character.
        return clean.Length <= maxLength ? clean : clean[..(char.IsHighSurrogate(clean[maxLength - 1]) ? maxLength - 1 : maxLength)];
    }

    /// <summary>Only the identifier of the image is kept, so no address from Steam reaches the browser.</summary>
    private static string? IconOf(string? address) =>
        address is not null && IconName().Match(address) is { Success: true } match ? match.Groups[1].Value : null;

    [GeneratedRegex(@"/([0-9a-fA-F]{40})\.jpg\z")]
    private static partial Regex IconName();

    private static double? PercentOf(JsonElement value)
    {
        var percent = double.NaN;
        var isNumber = value.ValueKind == JsonValueKind.Number ? value.TryGetDouble(out percent)
            : value.ValueKind == JsonValueKind.String && double.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out percent);
        return isNumber && percent is >= 0 and <= 100 ? percent : null;
    }

    /// <summary><paramref name="expected"/> are statuses that are not a success but that <paramref name="read"/> understands.</summary>
    private async Task<T> SendAsync<T>(
        Func<HttpRequestMessage> create, Func<HttpResponseMessage, CancellationToken, Task<T>> read, CancellationToken cancellationToken,
        params HttpStatusCode[] expected)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeLimit);
        try
        {
            using var client = clients.CreateClient(HttpClientName);
            using var request = create();
            using var response = await client.SendAsync(request, limit.Token);
            if (!expected.Contains(response.StatusCode))
            {
                response.EnsureSuccessStatusCode();
            }

            try
            {
                return await read(response, limit.Token);
            }
            catch (InvalidOperationException exception)
            {
                // A text with a bad escape or a charset that is not known.
                throw new SteamUnavailableException("Steam did not give a usable answer.", exception);
            }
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

    private sealed record SchemaAnswer(SchemaGame? Game);

    private sealed record SchemaGame(SchemaStats? AvailableGameStats);

    private sealed record SchemaStats(List<SchemaItem?>? Achievements);

    private sealed record SchemaItem(string? Name, string? DisplayName, int Hidden, string? Description, string? Icon, string? Icongray);

    private sealed record PercentagesAnswer(PercentagesContent? Achievementpercentages);

    private sealed record PercentagesContent(List<PercentageItem?>? Achievements);

    private sealed record PercentageItem(string? Name, JsonElement Percent);

    private sealed record PlayerAnswer(PlayerStats? Playerstats);

    private sealed record PlayerStats(bool Success, string? Error, List<PlayerItem?>? Achievements);

    private sealed record PlayerItem(string? Apiname, int Achieved, long Unlocktime);
}
