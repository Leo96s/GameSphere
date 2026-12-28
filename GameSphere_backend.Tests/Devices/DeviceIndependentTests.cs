#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Enums;
using GameSphere_backend.Features.Devices;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameSphere_backend.Tests.Devices;

/// <summary>Criteria 88 to 90, derived from the plan: races, header variants and secrets.</summary>
public sealed class DeviceIndependentTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    [Fact]
    public async Task Approving_the_same_code_twice_at_once_works_once()
    {
        var (owner, other) = await SeedUsersAsync();
        for (var round = 0; round < 3; round++)
        {
            var (_, code) = await StartPairingAsync();

            var answers = await Task.WhenAll(
                SendAsync(owner, HttpMethod.Post, $"/api/devices/pairings/{code}/approve"),
                SendAsync(other, HttpMethod.Post, $"/api/devices/pairings/{code}/approve"),
                SendAsync(owner, HttpMethod.Post, $"/api/devices/pairings/{code}/approve"));

            Assert.Equal(1, answers.Count(answer => answer.StatusCode == HttpStatusCode.NoContent));
            Assert.Equal(2, answers.Count(answer => answer.StatusCode == HttpStatusCode.NotFound));
        }
    }

    [Fact]
    public async Task Many_redeems_at_once_get_one_key_and_one_pc()
    {
        var (owner, _) = await SeedUsersAsync();
        var (deviceCode, code) = await StartPairingAsync();
        await SendAsync(owner, HttpMethod.Post, $"/api/devices/pairings/{code}/approve");

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => RedeemAsync(deviceCode)));

        Assert.Equal(1, answers.Count(answer => answer.StatusCode == HttpStatusCode.OK));
        foreach (var refused in answers.Where(answer => answer.StatusCode != HttpStatusCode.OK))
        {
            await AssertProblemAsync(refused, HttpStatusCode.BadRequest, "pairing_expired");
        }

        await using var context = CreateContext();
        Assert.Equal(1, await context.Devices.CountAsync(device => device.UserId == owner.Id, Token));
    }

    [Fact]
    public async Task Racing_for_the_tenth_place_gives_no_eleventh_pc()
    {
        var (owner, _) = await SeedUsersAsync();
        await using (var context = CreateContext())
        {
            for (var index = 0; index < 9; index++)
            {
                context.Devices.Add(new Device
                {
                    UserId = owner.Id,
                    Name = $"PC {index}",
                    Platform = "linux",
                    KeyHash = DeviceSecrets.Hash(Guid.NewGuid().ToString()),
                    AuthVersion = owner.AuthVersion,
                    CreatedAt = Clock.GetUtcNow().UtcDateTime,
                    LastUsedAt = Clock.GetUtcNow().UtcDateTime,
                });
            }

            await context.SaveChangesAsync(Token);
        }

        var codes = new List<string>();
        for (var index = 0; index < 5; index++)
        {
            var (deviceCode, code) = await StartPairingAsync();
            Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Post, $"/api/devices/pairings/{code}/approve")).StatusCode);
            codes.Add(deviceCode);
        }

        var answers = await Task.WhenAll(codes.Select(RedeemAsync));

        Assert.Equal(1, answers.Count(answer => answer.StatusCode == HttpStatusCode.OK));
        Assert.Equal(4, answers.Count(answer => answer.StatusCode == HttpStatusCode.Conflict));
        await using var after = CreateContext();
        Assert.Equal(10, await after.Devices.CountAsync(device => device.UserId == owner.Id, Token));
    }

    [Theory]
    [InlineData("Device {0}")]
    [InlineData("device {0}")]
    [InlineData("DEVICE {0}")]
    [InlineData("Device    {0}")]
    [InlineData("Device {0} extra")]
    [InlineData("Device ")]
    [InlineData("Device")]
    [InlineData("Bearer {0}")]
    public async Task No_form_of_the_header_reaches_what_a_pc_cannot(string form)
    {
        var (owner, _) = await SeedUsersAsync();
        await using (var context = CreateContext())
        {
            var admin = await context.Users.SingleAsync(user => user.Id == owner.Id, Token);
            admin.Role = UserRole.Admin;
            await context.SaveChangesAsync(Token);
        }

        owner.Role = UserRole.Admin;
        var key = await PairAsync(owner);
        var game = await CreateGameAsync(owner, "Celeste");

        foreach (var (method, path) in Forbidden(owner))
        {
            var status = await WithHeaderAsync(string.Format(form, key), method, path, cookieOf: null);
            Assert.True(status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"{method} {path}: {status}");
        }

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(owner, HttpMethod.Get, $"/api/library/{game}")).StatusCode);
    }

    [Theory]
    [InlineData("Device {0}")]
    [InlineData("device {0}")]
    [InlineData("Device    {0}")]
    public async Task With_the_cookie_of_another_person_the_pc_stays_a_pc(string form)
    {
        var (owner, other) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        var mine = await CreateGameAsync(owner, "Mine");
        var theirs = await CreateGameAsync(other, "Theirs");

        foreach (var (method, path) in Forbidden(owner))
        {
            Assert.Equal(HttpStatusCode.Forbidden, await WithHeaderAsync(string.Format(form, key), method, path, other));
        }

        Assert.Equal(HttpStatusCode.OK, await WithHeaderAsync(string.Format(form, key), HttpMethod.Get, $"/api/library/{mine}", other));
        Assert.Equal(HttpStatusCode.NotFound, await WithHeaderAsync(string.Format(form, key), HttpMethod.Get, $"/api/library/{theirs}", other));
        // A wrong key is not rescued by the cookie.
        Assert.Equal(HttpStatusCode.Unauthorized, await WithHeaderAsync(string.Format(form, "gsd_wrong"), HttpMethod.Get, "/api/library", other));
    }

    [Fact]
    public async Task No_secret_is_stored_listed_or_logged()
    {
        var (owner, _) = await SeedUsersAsync();
        var (deviceCode, userCode) = await StartPairingAsync();
        var plain = userCode.Replace("-", "");
        var listed = await (await SendAsync(owner, HttpMethod.Get, $"/api/devices/pairings/{userCode}")).Content.ReadAsStringAsync(Token);
        var waiting = await DumpAsync("DevicePairings");
        await SendAsync(owner, HttpMethod.Post, $"/api/devices/pairings/{userCode}/approve");
        var key = (await ReadAsync(await RedeemAsync(deviceCode))).GetProperty("token").GetString()!;
        await AsDeviceAsync(key, HttpMethod.Get, "/api/library");
        await AsDeviceAsync(key, HttpMethod.Get, "/api/devices");
        await SendAsync(owner, HttpMethod.Get, $"/api/devices/pairings/{userCode}");
        listed += await (await SendAsync(owner, HttpMethod.Get, "/api/devices")).Content.ReadAsStringAsync(Token);
        listed += await (await AsDeviceAsync(key, HttpMethod.Get, "/api/devices/current")).Content.ReadAsStringAsync(Token);

        var everything = waiting + await DumpAsync("Devices") + listed + Logs.Text;

        Assert.StartsWith("gsd_", key);
        foreach (var secret in new[] { key, key[4..], deviceCode, userCode, plain })
        {
            Assert.DoesNotContain(secret, everything, StringComparison.OrdinalIgnoreCase);
        }

        Assert.DoesNotContain(DeviceSecrets.Hash(key), listed);
    }

    [Fact]
    public async Task A_pc_unused_for_ninety_days_is_gone_and_frees_its_place()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        Clock.Advance(TimeSpan.FromDays(89));
        Assert.Equal(HttpStatusCode.OK, (await AsDeviceAsync(key, HttpMethod.Get, "/api/library")).StatusCode);
        Clock.Advance(TimeSpan.FromDays(91));

        Assert.Equal(HttpStatusCode.Unauthorized, (await AsDeviceAsync(key, HttpMethod.Get, "/api/library")).StatusCode);
        Assert.Equal("[]", await ListAsync(owner));
    }

    private async Task<string> ListAsync(User user)
    {
        // The token of the session is made with the real clock, so it still works.
        return await (await SendAsync(user, HttpMethod.Get, "/api/devices")).Content.ReadAsStringAsync(Token);
    }

    private async Task<string> DumpAsync(string table)
    {
        await using var context = CreateContext();
#pragma warning disable EF1002
        var rows = await context.Database.SqlQueryRaw<string>($"SELECT row_to_json(t)::text AS \"Value\" FROM \"{table}\" AS t").ToListAsync(Token);
#pragma warning restore EF1002
        Assert.NotEmpty(rows);
        return string.Join('\n', rows);
    }

    private static (HttpMethod, string)[] Forbidden(User user) =>
    [
        (HttpMethod.Delete, "/api/devices/1"),
        (HttpMethod.Get, "/api/devices/pairings/BBBB-BBBB"),
        (HttpMethod.Post, "/api/devices/pairings/BBBB-BBBB/approve"),
        (HttpMethod.Post, "/api/devices/pairings/BBBB-BBBB/deny"),
        (HttpMethod.Delete, "/api/steam"),
        (HttpMethod.Post, "/api/steam/link"),
        (HttpMethod.Post, "/api/steam/link/confirm"),
        (HttpMethod.Get, $"/api/User/by-id/{user.Id}"),
        (HttpMethod.Post, $"/api/User/{user.Id}/deactivate"),
    ];

    private async Task<HttpStatusCode> WithHeaderAsync(string authorization, HttpMethod method, string path, User? cookieOf)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.TryAddWithoutValidation("Authorization", authorization);
        if (cookieOf is not null)
        {
            using var session = CreateAuthorizedRequest(HttpMethod.Get, path, cookieOf);
            request.Headers.Add("Cookie", $"gamesphere_access_token={session.Headers.Authorization!.Parameter}");
            request.Headers.Add("Origin", "https://localhost");
        }

        if (method == HttpMethod.Put)
        {
            request.Content = System.Net.Http.Json.JsonContent.Create(new { minutes = 1 });
        }

        return (await Client.SendAsync(request, Token)).StatusCode;
    }
}
