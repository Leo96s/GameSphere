#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace GameSphere_backend.Tests.Steam;

/// <summary>Answers like Steam, without any network.</summary>
public sealed class StubSteamHandler : HttpMessageHandler
{
    public ConcurrentQueue<(Uri Uri, string Body, string? Key)> Requests { get; } = new();

    public bool ConfirmsLogin { get; set; } = true;

    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;

    /// <summary>Null is a profile that hides its games.</summary>
    public List<(int Id, string Name, long Minutes)>? Games { get; set; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
        Requests.Enqueue((request.RequestUri!, body, request.Headers.TryGetValues("x-webapi-key", out var keys) ? keys.Single() : null));
        if (request.RequestUri!.Host == "steamcommunity.com")
        {
            return Text($"ns:http://specs.openid.net/auth/2.0\nis_valid:{(ConfirmsLogin ? "true" : "false")}\n");
        }

        object answer = Games is null
            ? new { }
            : new { game_count = Games.Count, games = Games.Select(game => new { appid = game.Id, name = game.Name, playtime_forever = game.Minutes }) };
        return Text(JsonSerializer.Serialize(new { response = answer }));
    }

    private HttpResponseMessage Text(string content) => new(Status) { Content = new StringContent(content, Encoding.UTF8, "application/json") };
}
