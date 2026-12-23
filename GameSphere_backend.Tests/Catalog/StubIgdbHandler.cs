#nullable enable

using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace GameSphere_backend.Tests.Catalog;

/// <summary>Answers like Twitch and IGDB, without any network.</summary>
public sealed class StubIgdbHandler : HttpMessageHandler
{
    private int _tokens;

    public ConcurrentQueue<(Uri Uri, string Body, string? Authorization)> Requests { get; } = new();

    public string Games { get; set; } = "[]";

    /// <summary>The play lengths, which are asked for apart from the games.</summary>
    public string Times { get; set; } = "[]";

    /// <summary>Answers for the lookup by Steam number, when a test asks both questions.</summary>
    public string? ExternalGames { get; set; }

    public Func<HttpResponseMessage>? NextGamesResponse { get; set; }

    public int TokenRequests => _tokens;

    public string[] Queries => Requests.Where(request => request.Uri.Host == "api.igdb.com" && !IsTimes(request.Uri)).Select(request => request.Body).ToArray();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Enqueue((request.RequestUri!, body, request.Headers.Authorization?.ToString()));
        if (request.RequestUri!.Host == "id.twitch.tv")
        {
            var number = Interlocked.Increment(ref _tokens);
            return Json($$"""{"access_token":"token-{{number}}","expires_in":5000000,"token_type":"bearer"}""");
        }

        if (IsTimes(request.RequestUri))
        {
            return Json(Times);
        }

        var next = NextGamesResponse;
        NextGamesResponse = null;
        return next?.Invoke() ?? Json(ExternalGames is { } external && request.RequestUri.AbsolutePath.EndsWith("/external_games", StringComparison.Ordinal)
            ? external
            : Games);
    }

    private static bool IsTimes(Uri address) => address.AbsolutePath.EndsWith("/game_time_to_beats", StringComparison.Ordinal);

    public static HttpResponseMessage Json(string content, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };
}
