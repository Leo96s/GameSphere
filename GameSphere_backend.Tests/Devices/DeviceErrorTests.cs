#nullable enable

using System;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Devices;

/// <summary>Outside Development the error page answers an exception, also to a PC.</summary>
public sealed class DeviceErrorTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    [Fact]
    public async Task An_internal_error_is_not_a_refusal()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = "gsd_" + Guid.NewGuid().ToString("N");
        await using (var context = CreateContext())
        {
            context.Devices.Add(new Device
            {
                UserId = owner.Id,
                Name = "PC",
                Platform = "linux",
                KeyHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(key))),
                AuthVersion = owner.AuthVersion,
                CreatedAt = DateTime.UtcNow,
                LastUsedAt = DateTime.UtcNow,
            });
            await context.SaveChangesAsync(Token);
        }

        await using var site = Factory.WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Production");
            builder.UseSetting("Cors:AllowedOrigins:0", "https://games.example.test");
            builder.UseSetting("AllowedHosts", "localhost");
            builder.ConfigureTestServices(ConfigureServices);
        });
        using var client = site.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        Igdb.NextGamesResponse = () => throw new InvalidOperationException("Broken on purpose.");

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/catalog/games?title=Celeste");
        request.Headers.Add("Authorization", $"Device {key}");
        var failed = await client.SendAsync(request, Token);
        using var direct = new HttpRequestMessage(HttpMethod.Get, "/Home/Error");
        direct.Headers.Add("Authorization", $"Device {key}");

        Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
        // Asked for on its own, the page stays closed to a PC.
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(direct, Token)).StatusCode);
    }
}
