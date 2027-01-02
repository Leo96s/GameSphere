#nullable enable

using System;
using System.Collections.Concurrent;
using System.Data.Common;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Data;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace GameSphere_backend.Tests.WarmUp;

/// <summary>The request that wakes a sleeping server, without a session and without the database.</summary>
public sealed class WarmUpTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const string Path = "/api/warm-up";
    private const int Limit = 30;

    private readonly CommandLog _commands = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        // The workers of the site read the database on their own, at any moment.
        foreach (var worker in services.Where(service => service.ServiceType == typeof(IHostedService)
            && service.ImplementationType?.Assembly == typeof(AppDbContext).Assembly).ToList())
        {
            services.Remove(worker);
        }

        services.ConfigureDbContext<AppDbContext>(options => options.AddInterceptors(_commands));
    }

    [Fact]
    public async Task It_answers_without_a_session_with_nothing()
    {
        using var response = await Client.GetAsync(Path, Token);

        await AssertWarmAsync(response);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("gamesphere_access_token=not-a-token", null)]
    [InlineData(null, "Bearer not-a-token")]
    [InlineData(null, "Device gsd_wrong")]
    [InlineData(null, "Device ")]
    [InlineData("gamesphere_access_token=not-a-token", "Device gsd_wrong")]
    public async Task It_never_runs_a_database_command(string? cookie, string? authorization)
    {
        _commands.Clear();

        using var response = await SendWarmUpAsync(cookie, authorization);

        await AssertWarmAsync(response);
        Assert.Empty(_commands.Lines);
    }

    [Fact]
    public async Task An_expired_session_cookie_is_not_looked_at()
    {
        var credentials = new SigningCredentials(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes("test-secret-with-at-least-thirty-two-bytes")), SecurityAlgorithms.HmacSha256);
        var expired = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken(
            "gamesphere-tests", "gamesphere-tests", expires: DateTime.UtcNow.AddHours(-1), signingCredentials: credentials));
        _commands.Clear();

        using var response = await SendWarmUpAsync($"gamesphere_access_token={expired}", null);

        await AssertWarmAsync(response);
        Assert.Empty(_commands.Lines);
    }

    [Fact]
    public async Task The_key_of_a_pc_is_not_read_while_it_works_or_after_it_expires()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);

        foreach (var passed in new[] { TimeSpan.FromHours(2), TimeSpan.FromDays(100) })
        {
            Clock.Advance(passed);
            _commands.Clear();

            using var response = await AsDeviceAsync(key, HttpMethod.Get, Path);

            await AssertWarmAsync(response);
            Assert.Empty(_commands.Lines);
        }
    }

    [Fact]
    public async Task The_key_of_a_pc_is_still_read_everywhere_else()
    {
        _commands.Clear();

        using var response = await AsDeviceAsync("gsd_wrong", HttpMethod.Get, "/api/library");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.NotEmpty(_commands.Lines);
    }

    [Fact]
    public async Task Each_address_has_its_own_limit()
    {
        for (var count = 0; count < Limit; count++)
        {
            Assert.Equal(HttpStatusCode.NoContent, await FromAsync("192.0.2.1"));
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, await FromAsync("192.0.2.1"));
        Assert.Equal(HttpStatusCode.NoContent, await FromAsync("192.0.2.2"));
    }

    [Fact]
    public async Task Its_limit_is_not_that_of_signing_in()
    {
        var statuses = new ConcurrentQueue<HttpStatusCode>();
        for (var count = 0; count <= Limit; count++)
        {
            statuses.Enqueue((await Client.GetAsync(Path, Token)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, statuses.Last());
        var login = await SendAsync(null, HttpMethod.Post, "/api/User/login", new { email = "nobody@example.test", password = "Wrong-password-123" });
        Assert.NotEqual(HttpStatusCode.TooManyRequests, login.StatusCode);
    }

    [Fact]
    public async Task Signing_in_too_often_does_not_stop_it()
    {
        HttpStatusCode login = default;
        for (var count = 0; count <= 20; count++)
        {
            login = (await SendAsync(null, HttpMethod.Post, "/api/User/login", new { email = "nobody@example.test", password = "Wrong-password-123" })).StatusCode;
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, login);
        using var response = await Client.GetAsync(Path, Token);
        await AssertWarmAsync(response);
    }

    private async Task<HttpResponseMessage> SendWarmUpAsync(string? cookie, string? authorization)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, Path);
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        if (authorization is not null)
        {
            request.Headers.TryAddWithoutValidation("Authorization", authorization);
        }

        return await Client.SendAsync(request, Token);
    }

    private async Task<HttpStatusCode> FromAsync(string address)
    {
        var server = (TestServer)Services.GetRequiredService<IServer>();
        var answer = await server.SendAsync(context =>
        {
            context.Connection.RemoteIpAddress = IPAddress.Parse(address);
            context.Request.Scheme = "https";
            context.Request.Host = new("localhost");
            context.Request.Method = "GET";
            context.Request.Path = Path;
        }, Token);
        return (HttpStatusCode)answer.Response.StatusCode;
    }

    private static async Task AssertWarmAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl?.ToString());
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(Token));
    }

    private sealed class CommandLog : DbCommandInterceptor
    {
        private readonly ConcurrentQueue<string> _lines = new();

        public string[] Lines => [.. _lines];

        public void Clear() => _lines.Clear();

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            _lines.Enqueue(command.CommandText);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            _lines.Enqueue(command.CommandText);
            return ValueTask.FromResult(result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<object> result, CancellationToken cancellationToken = default)
        {
            _lines.Enqueue(command.CommandText);
            return ValueTask.FromResult(result);
        }
    }
}
