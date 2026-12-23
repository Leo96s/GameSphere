#nullable enable

using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Catalog;
using GameSphere_backend.Tests.Infrastructure;
using GameSphere_backend.Tests.Steam;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameSphere_backend.Tests.Devices;

/// <summary>A site with a movable clock, the stubs of the outside services, and PCs that can be linked.</summary>
public abstract class DeviceTestBase : UserAccountTestBase
{
    protected const string SteamId = "76561197960287930";
    protected readonly ManualClock Clock = new();
    protected readonly StubSteamHandler Steam = new();
    protected readonly StubIgdbHandler Igdb = new();
    protected readonly LogCapture Logs = new();

    protected DeviceTestBase(PostgreSqlFixture database) : base(database)
    {
    }

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>Off for the tests of a site without a catalogue.</summary>
    protected virtual bool HasCatalog => true;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(Clock);
        services.AddSingleton<ILoggerProvider>(Logs);
        services.Configure<SteamOptions>(options =>
        {
            options.ApiKey = "test-key";
            options.SiteUrl = "https://games.example.test";
        });
        services.AddHttpClient(SteamClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Steam);
        services.Configure<CatalogOptions>(options =>
        {
            options.ClientId = HasCatalog ? "test-client" : "";
            options.ClientSecret = HasCatalog ? "test-secret" : "";
        });
        services.AddHttpClient(IgdbClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Igdb);
    }

    protected async Task<HttpResponseMessage> SendAsync(User? user, HttpMethod method, string uri, object? body = null)
    {
        using var request = user is null ? new HttpRequestMessage(method, uri) : CreateAuthorizedRequest(method, uri, user);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await Client.SendAsync(request, Token);
    }

    protected async Task<HttpResponseMessage> AsDeviceAsync(string key, HttpMethod method, string uri, object? body = null)
    {
        using var request = new HttpRequestMessage(method, uri);
        request.Headers.Add("Authorization", $"Device {key}");
        if (body is not null)
        {
            request.Content = body as HttpContent ?? JsonContent.Create(body);
        }

        return await Client.SendAsync(request, Token);
    }

    protected async Task<(string DeviceCode, string UserCode)> StartPairingAsync(string name = "My PC", string platform = "linux")
    {
        var answer = await ReadAsync(await SendAsync(null, HttpMethod.Post, "/api/devices/pairings", new { name, platform }));
        return (answer.GetProperty("deviceCode").GetString()!, answer.GetProperty("userCode").GetString()!);
    }

    protected Task<HttpResponseMessage> RedeemAsync(string deviceCode) =>
        SendAsync(null, HttpMethod.Post, "/api/devices/pairings/token", new { deviceCode });

    protected async Task<string> PairAsync(User user, string name = "My PC")
    {
        var (deviceCode, userCode) = await StartPairingAsync(name);
        var approval = await SendAsync(user, HttpMethod.Post, $"/api/devices/pairings/{userCode}/approve");
        Assert.Equal(HttpStatusCode.NoContent, approval.StatusCode);
        return (await ReadAsync(await RedeemAsync(deviceCode))).GetProperty("token").GetString()!;
    }

    protected async Task<int> CreateGameAsync(User user, string title)
    {
        var response = await SendAsync(user, HttpMethod.Post, "/api/library", new { title });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetInt32();
    }

    protected async Task<JsonElement> GameAsync(User user, int game) =>
        await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}"));

    protected async Task LinkSteamAsync(User user)
    {
        var started = await ReadAsync(await SendAsync(user, HttpMethod.Post, "/api/steam/link"));
        var address = new Uri(started.GetProperty("url").GetString()!);
        var returnTo = QueryHelpers.ParseQuery(address.Query)["openid.return_to"].ToString();
        var identity = $"https://steamcommunity.com/openid/id/{SteamId}";
        var answer = QueryHelpers.ParseQuery(new Uri(returnTo).Query).ToDictionary(item => item.Key, item => item.Value.ToString());
        answer["openid.ns"] = "http://specs.openid.net/auth/2.0";
        answer["openid.mode"] = "id_res";
        answer["openid.op_endpoint"] = "https://steamcommunity.com/openid/login";
        answer["openid.claimed_id"] = identity;
        answer["openid.identity"] = identity;
        answer["openid.return_to"] = returnTo;
        answer["openid.response_nonce"] = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ") + Guid.NewGuid().ToString("N");
        answer["openid.assoc_handle"] = "1234567890";
        answer["openid.signed"] = "signed,op_endpoint,claimed_id,identity,return_to,response_nonce,assoc_handle";
        answer["openid.sig"] = "c2lnbmF0dXJl";
        var confirmed = await SendAsync(user, HttpMethod.Post, "/api/steam/link/confirm", answer);
        Assert.Equal(HttpStatusCode.NoContent, confirmed.StatusCode);
    }

    protected static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync(Token);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} {text}");
        return JsonSerializer.Deserialize<JsonElement>(text);
    }

    protected static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        var text = await response.Content.ReadAsStringAsync(Token);
        Assert.True(status == response.StatusCode, $"{(int)response.StatusCode} {text}");
        Assert.Equal(code, JsonSerializer.Deserialize<JsonElement>(text).GetProperty("code").GetString());
    }

    protected sealed class ManualClock : TimeProvider
    {
        private TimeSpan _offset = TimeSpan.Zero;

        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + _offset;

        public void Advance(TimeSpan time) => _offset += time;
    }

    protected sealed class LogCapture : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _lines = new();

        public string Text => string.Join('\n', _lines);

        public ILogger CreateLogger(string categoryName) => new Writer(_lines, categoryName);

        public void Dispose()
        {
        }

        private sealed class Writer(ConcurrentQueue<string> lines, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                lines.Enqueue($"{category}: {formatter(state, exception)} {exception}");
        }
    }
}
