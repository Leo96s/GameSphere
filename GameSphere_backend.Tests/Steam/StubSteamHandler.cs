#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.WebUtilities;

namespace GameSphere_backend.Tests.Steam;

/// <summary>Answers like Steam, without any network.</summary>
public sealed class StubSteamHandler : HttpMessageHandler
{
    public ConcurrentQueue<(Uri Uri, string Body, string? Key)> Requests { get; } = new();

    public bool ConfirmsLogin { get; set; } = true;

    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    /// <summary>Null is a profile that hides its games.</summary>
    public List<(int Id, string Name, long Minutes)>? Games { get; set; } = [];

    /// <summary>The achievements of each game. A game that is not here has none.</summary>
    public Dictionary<int, List<StubAchievement>> Achievements { get; } = [];

    /// <summary>What each account has, by api name, with the unix time.</summary>
    public Dictionary<(string SteamId, int AppId), Dictionary<string, long>> Unlocked { get; } = [];

    /// <summary>Games whose player request fails with this status and body.</summary>
    public Dictionary<int, (HttpStatusCode Status, string Body)> PlayerFailures { get; } = [];

    public bool IsPrivate { get; set; }

    public Func<Task>? BeforePlayerAnswer { get; set; }

    /// <summary>Answers a request in place of the usual answer, when it does not give null.</summary>
    public Func<Uri, CancellationToken, Task<HttpResponseMessage?>>? Override { get; set; }

    public int Count(string method, int appId) => Requests.Count(request => request.Uri.AbsolutePath.Contains(method)
        && (request.Uri.Query.EndsWith($"appid={appId}") || request.Uri.Query.Contains($"appid={appId}&") || request.Uri.Query.EndsWith($"gameid={appId}")));

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Enqueue((request.RequestUri!, body, request.Headers.TryGetValues("x-webapi-key", out var keys) ? keys.Single() : null));
        if (request.RequestUri!.Host == "steamcommunity.com")
        {
            return Text($"ns:http://specs.openid.net/auth/2.0\nis_valid:{(ConfirmsLogin ? "true" : "false")}\n");
        }

        if (Override is { } replace && await replace(request.RequestUri, cancellationToken) is { } replaced)
        {
            return replaced;
        }

        var path = request.RequestUri.AbsolutePath;
        var query = QueryHelpers.ParseQuery(request.RequestUri.Query);
        if (path.Contains("GetSchemaForGame"))
        {
            return Schema(int.Parse(query["appid"]!), query["l"]!);
        }

        if (path.Contains("GetGlobalAchievementPercentages"))
        {
            return Percentages(int.Parse(query["gameid"]!));
        }

        if (path.Contains("GetPlayerAchievements"))
        {
            if (BeforePlayerAnswer is { } before)
            {
                await before();
            }

            return Player(query["steamid"]!, int.Parse(query["appid"]!));
        }

        object answer = Games is null
            ? new { }
            : new { game_count = Games.Count, games = Games.Select(game => new { appid = game.Id, name = game.Name, playtime_forever = game.Minutes }) };
        return Text(JsonSerializer.Serialize(new { response = answer }));
    }

    public static string IconOf(string name, bool gray = false) =>
        Convert.ToHexStringLower(SHA1.HashData(Encoding.UTF8.GetBytes(name + (gray ? "gray" : ""))));

    private HttpResponseMessage Schema(int appId, string language)
    {
        if (!Achievements.TryGetValue(appId, out var list))
        {
            return Text("""{"game":{}}""");
        }

        var address = $"https://steamcdn-a.akamaihd.net/steamcommunity/public/images/apps/{appId}/";
        var achievements = list.Select(item => new
        {
            name = item.Name,
            displayName = $"{item.Name} {language}",
            hidden = item.IsHidden ? 1 : 0,
            description = item.IsHidden ? null : item.Description ?? $"About {item.Name} {language}",
            icon = address + IconOf(item.Name) + ".jpg",
            icongray = address + IconOf(item.Name, gray: true) + ".jpg",
        });
        return Text(JsonSerializer.Serialize(new { game = new { availableGameStats = new { achievements } } }));
    }

    private HttpResponseMessage Percentages(int appId)
    {
        if (!Achievements.TryGetValue(appId, out var list))
        {
            return Text("{}", HttpStatusCode.Forbidden);
        }

        var achievements = list.Where(item => item.Percent is not null)
            .Select(item => new { name = item.Name, percent = item.Percent!.Value.ToString(CultureInfo.InvariantCulture) });
        return Text(JsonSerializer.Serialize(new { achievementpercentages = new { achievements } }));
    }

    private HttpResponseMessage Player(string steamId, int appId)
    {
        if (IsPrivate)
        {
            return Text("""{"playerstats":{"error":"Profile is not public","success":false}}""", HttpStatusCode.Forbidden);
        }

        if (PlayerFailures.TryGetValue(appId, out var failure))
        {
            return Text(failure.Body, failure.Status);
        }

        var unlocked = Unlocked.GetValueOrDefault((steamId, appId)) ?? [];
        var achievements = (Achievements.GetValueOrDefault(appId) ?? []).Select(item => new
        {
            apiname = item.Name,
            achieved = unlocked.ContainsKey(item.Name) ? 1 : 0,
            unlocktime = unlocked.GetValueOrDefault(item.Name),
        });
        return Text(JsonSerializer.Serialize(new { playerstats = new { success = true, achievements } }));
    }

    private HttpResponseMessage Text(string content, HttpStatusCode status) =>
        new(status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };

    private HttpResponseMessage Text(string content) => new(Status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };
}

public sealed record StubAchievement(string Name, double? Percent, bool IsHidden = false, string? Description = null);
