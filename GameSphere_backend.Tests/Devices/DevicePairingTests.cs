#nullable enable

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Interfaces;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Services;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Devices;

/// <summary>Linking a PC to an account and unlinking it.</summary>
public sealed class DevicePairingTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const string Pairings = "/api/devices/pairings";

    [Fact]
    public async Task A_confirmed_code_gives_a_key_once()
    {
        var (owner, _) = await SeedUsersAsync();
        var started = await ReadAsync(await SendAsync(null, HttpMethod.Post, Pairings, new { name = "Living room", platform = "windows" }));
        var deviceCode = started.GetProperty("deviceCode").GetString()!;
        var userCode = started.GetProperty("userCode").GetString()!;
        Assert.Matches("^[BCDFGHJKLMNPQRSTVWXZ]{4}-[BCDFGHJKLMNPQRSTVWXZ]{4}$", userCode);
        Assert.Matches("^[A-Za-z0-9_-]{43}$", deviceCode);
        Assert.Equal(600, started.GetProperty("expiresInSeconds").GetInt32());
        Assert.Equal(5, started.GetProperty("intervalSeconds").GetInt32());
        await AssertProblemAsync(await RedeemAsync(deviceCode), HttpStatusCode.BadRequest, "pairing_pending");

        var shown = await ReadAsync(await SendAsync(owner, HttpMethod.Get, $"{Pairings}/{userCode.ToLowerInvariant().Replace("-", "")}"));
        Assert.Equal("Living room", shown.GetProperty("name").GetString());
        Assert.Equal("windows", shown.GetProperty("platform").GetString());
        Assert.True(shown.TryGetProperty("createdAt", out _));
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Post, $"{Pairings}/{userCode}/approve")).StatusCode);

        var token = (await ReadAsync(await RedeemAsync(deviceCode))).GetProperty("token").GetString()!;
        Assert.Matches("^gsd_[A-Za-z0-9_-]{43}$", token);
        await AssertProblemAsync(await RedeemAsync(deviceCode), HttpStatusCode.BadRequest, "pairing_expired");
        await AssertProblemAsync(await SendAsync(owner, HttpMethod.Get, $"{Pairings}/{userCode}"), HttpStatusCode.NotFound, "pairing_not_found");
        var current = await ReadAsync(await AsDeviceAsync(token, HttpMethod.Get, "/api/devices/current"));
        Assert.Equal("Living room", current.GetProperty("name").GetString());

        // Only hashes are kept, and nothing of this is logged or listed.
        var stored = await StoredTextAsync();
        var listed = await (await SendAsync(owner, HttpMethod.Get, "/api/devices")).Content.ReadAsStringAsync(Token);
        foreach (var secret in new[] { token, token[4..], deviceCode, userCode, userCode.Replace("-", "") })
        {
            Assert.DoesNotContain(secret, stored);
            Assert.DoesNotContain(secret, listed);
            Assert.DoesNotContain(secret, Logs.Text, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(token))), stored);
    }

    /// <summary>The app shows who the PC belongs to. Nobody else needs it, so the list of PCs stays as it was.</summary>
    [Fact]
    public async Task The_pc_reads_only_the_name_of_its_account_and_the_list_of_pcs_does_not_change()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);

        var current = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Get, "/api/devices/current"));
        var account = current.GetProperty("account");
        Assert.Equal(["firstName", "lastName"], account.EnumerateObject().Select(property => property.Name).Order());
        Assert.Equal(owner.FirstName, account.GetProperty("firstName").GetString());
        Assert.Equal(owner.LastName, account.GetProperty("lastName").GetString());
        var listed = Assert.Single((await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/devices"))).EnumerateArray());
        Assert.Equal(
            ["createdAt", "id", "lastUsedAt", "name", "platform"], listed.EnumerateObject().Select(property => property.Name).Order());
    }

    private async Task<string> StoredTextAsync()
    {
        await using var context = CreateContext();
        var rows = await context.Database.SqlQueryRaw<string>(
            """SELECT row_to_json(d)::text AS "Value" FROM "Devices" d UNION ALL SELECT row_to_json(p)::text FROM "DevicePairings" p""").ToListAsync(Token);
        return string.Join('\n', rows);
    }

    [Theory]
    [InlineData("", "linux")]
    [InlineData("   ", "linux")]
    [InlineData("a\u0000b", "linux")]
    [InlineData("a\nb", "linux")]
    [InlineData("1234567890123456789012345678901234567890123456789012345678901", "linux")]
    [InlineData("PC", "mac")]
    [InlineData("PC", "Linux")]
    [InlineData(null, "linux")]
    [InlineData("PC", null)]
    public async Task Invalid_pc_is_refused(string? name, string? platform)
    {
        var response = await SendAsync(null, HttpMethod.Post, Pairings, new { name, platform });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task A_code_is_decided_once_and_only_with_a_session()
    {
        var (owner, other) = await SeedUsersAsync();
        var (deviceCode, userCode) = await StartPairingAsync();
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(null, HttpMethod.Post, $"{Pairings}/{userCode}/approve")).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Post, $"{Pairings}/{userCode}/deny")).StatusCode);

        await AssertProblemAsync(await SendAsync(other, HttpMethod.Post, $"{Pairings}/{userCode}/approve"), HttpStatusCode.NotFound, "pairing_not_found");
        await AssertProblemAsync(await SendAsync(owner, HttpMethod.Post, $"{Pairings}/{userCode}/deny"), HttpStatusCode.NotFound, "pairing_not_found");
        await AssertProblemAsync(await SendAsync(owner, HttpMethod.Get, $"{Pairings}/{userCode}"), HttpStatusCode.NotFound, "pairing_not_found");
        await AssertProblemAsync(await SendAsync(owner, HttpMethod.Get, $"{Pairings}/nonsense"), HttpStatusCode.NotFound, "pairing_not_found");
        await AssertProblemAsync(await RedeemAsync(deviceCode), HttpStatusCode.BadRequest, "pairing_expired");
        await AssertProblemAsync(await RedeemAsync("unknown"), HttpStatusCode.BadRequest, "pairing_expired");
    }

    [Fact]
    public async Task A_code_expires_after_ten_minutes()
    {
        var (owner, _) = await SeedUsersAsync();
        var (pending, userCode) = await StartPairingAsync();
        var (approved, approvedCode) = await StartPairingAsync();
        await SendAsync(owner, HttpMethod.Post, $"{Pairings}/{approvedCode}/approve");

        Clock.Advance(TimeSpan.FromMinutes(11));

        await AssertProblemAsync(await SendAsync(owner, HttpMethod.Get, $"{Pairings}/{userCode}"), HttpStatusCode.NotFound, "pairing_not_found");
        await AssertProblemAsync(await SendAsync(owner, HttpMethod.Post, $"{Pairings}/{userCode}/approve"), HttpStatusCode.NotFound, "pairing_not_found");
        await AssertProblemAsync(await RedeemAsync(pending), HttpStatusCode.BadRequest, "pairing_expired");
        await AssertProblemAsync(await RedeemAsync(approved), HttpStatusCode.BadRequest, "pairing_expired");
    }

    [Fact]
    public async Task Two_requests_at_once_get_one_key()
    {
        var (owner, _) = await SeedUsersAsync();
        for (var round = 0; round < 3; round++)
        {
            var (deviceCode, userCode) = await StartPairingAsync();
            await SendAsync(owner, HttpMethod.Post, $"{Pairings}/{userCode}/approve");

            var responses = await Task.WhenAll(RedeemAsync(deviceCode), RedeemAsync(deviceCode), RedeemAsync(deviceCode));

            Assert.Single(responses, response => response.StatusCode == HttpStatusCode.OK);
            Assert.Equal(2, responses.Count(response => response.StatusCode == HttpStatusCode.BadRequest));
        }

        Assert.Equal(3, (await ListAsync(owner)).GetArrayLength());
    }

    [Fact]
    public async Task An_account_has_at_most_ten_pcs()
    {
        var (owner, _) = await SeedUsersAsync();
        var (waiting, waitingCode) = await StartPairingAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Post, $"{Pairings}/{waitingCode}/approve")).StatusCode);
        await AddDevicesAsync(owner, 10);

        // Checked again when the key is given.
        await AssertProblemAsync(await RedeemAsync(waiting), HttpStatusCode.Conflict, "device_limit");
        var (_, userCode) = await StartPairingAsync();
        await AssertProblemAsync(await SendAsync(owner, HttpMethod.Post, $"{Pairings}/{userCode}/approve"), HttpStatusCode.Conflict, "device_limit");
        Assert.Equal(10, (await ListAsync(owner)).GetArrayLength());

        // A PC that was not used for 90 days is not listed and does not take a place.
        Clock.Advance(TimeSpan.FromDays(91));
        Assert.Equal(0, (await ListAsync(owner)).GetArrayLength());
        var (_, later) = await StartPairingAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Post, $"{Pairings}/{later}/approve")).StatusCode);
    }

    [Fact]
    public async Task The_sweeper_deletes_unused_pcs_and_expired_codes()
    {
        var (owner, other) = await SeedUsersAsync();
        await PairAsync(owner);
        await StartPairingAsync();
        Clock.Advance(TimeSpan.FromDays(89));
        var recent = await PairAsync(other);
        Clock.Advance(TimeSpan.FromDays(2));
        await using var context = CreateContext();
        using var sweeper = new AccountAnonymizationSweeper(Services.GetRequiredService<IServiceScopeFactory>());

        await sweeper.StartAsync(Token);
        for (var attempt = 0; attempt < 100 && await CountDevicesAsync(owner) + await CountPairingsAsync() > 0; attempt++)
        {
            await Task.Delay(100, Token);
        }

        await sweeper.StopAsync(Token);
        Assert.Equal((0, 0), (await CountDevicesAsync(owner), await CountPairingsAsync()));
        Assert.Equal(1, await CountDevicesAsync(other));
        Assert.Equal(HttpStatusCode.OK, (await AsDeviceAsync(recent, HttpMethod.Get, "/api/library")).StatusCode);

        async Task<int> CountDevicesAsync(User user) => await context.Database
            .SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM "Devices" WHERE "UserId" = {user.Id}""").SingleAsync(Token);

        async Task<int> CountPairingsAsync() => await context.Database
            .SqlQuery<int>($"""SELECT count(*)::int AS "Value" FROM "DevicePairings" WHERE "ExpiresAt" <= {Clock.GetUtcNow().UtcDateTime}""").SingleAsync(Token);
    }

    [Fact]
    public async Task The_sweeper_deletes_pcs_from_before_a_new_password()
    {
        var (owner, other) = await SeedUsersAsync();
        await PairAsync(owner);
        await PairAsync(other);
        await ChangeAccountAsync(owner, "AuthVersion");
        await using var context = CreateContext();
        using var sweeper = new AccountAnonymizationSweeper(Services.GetRequiredService<IServiceScopeFactory>());

        await sweeper.StartAsync(Token);
        for (var attempt = 0; attempt < 50 && await context.Devices.AnyAsync(device => device.UserId == owner.Id, Token); attempt++)
        {
            await Task.Delay(100, Token);
        }

        await sweeper.StopAsync(Token);
        Assert.False(await context.Devices.AnyAsync(device => device.UserId == owner.Id, Token));
        Assert.Equal(1, await context.Devices.CountAsync(device => device.UserId == other.Id, Token));
    }

    private async Task AddDevicesAsync(User user, int count)
    {
        await using var context = CreateContext();
        await context.Database.ExecuteSqlAsync(
            $"""
            INSERT INTO "Devices" ("UserId", "Name", "Platform", "KeyHash", "AuthVersion", "CreatedAt", "LastUsedAt")
            SELECT {user.Id}, 'PC ' || number, 'linux', md5(random()::text || number), {user.AuthVersion}, now(), now()
            FROM generate_series(1, {count}) AS number
            """, Token);
    }

    [Theory]
    [InlineData("isActive")]
    [InlineData("AuthVersion")]
    public async Task No_key_for_a_changed_account(string change)
    {
        var (owner, _) = await SeedUsersAsync();
        var (deviceCode, userCode) = await StartPairingAsync();
        await SendAsync(owner, HttpMethod.Post, $"{Pairings}/{userCode}/approve");

        await ChangeAccountAsync(owner, change);

        await AssertProblemAsync(await RedeemAsync(deviceCode), HttpStatusCode.BadRequest, "pairing_expired");
    }

    [Theory]
    [InlineData("isActive")]
    [InlineData("AuthVersion")]
    public async Task A_changed_account_refuses_its_pcs(string change)
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);

        await ChangeAccountAsync(owner, change);

        Assert.Equal(HttpStatusCode.Unauthorized, (await AsDeviceAsync(key, HttpMethod.Get, "/api/library")).StatusCode);
    }

    private async Task ChangeAccountAsync(User user, string change)
    {
        await using var context = CreateContext();
        var account = await context.Users.SingleAsync(candidate => candidate.Id == user.Id, Token);
        if (change == "isActive")
        {
            account.isActive = false;
        }
        else
        {
            account.AuthVersion++;
        }

        await context.SaveChangesAsync(Token);
    }

    [Fact]
    public async Task A_key_expires_after_ninety_days_without_use()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        var first = await LastUsedAsync(owner);

        Clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Equal(HttpStatusCode.OK, (await AsDeviceAsync(key, HttpMethod.Get, "/api/library")).StatusCode);
        Assert.Equal(first, await LastUsedAsync(owner));

        Clock.Advance(TimeSpan.FromDays(89));
        Assert.Equal(HttpStatusCode.OK, (await AsDeviceAsync(key, HttpMethod.Get, "/api/library")).StatusCode);
        Assert.True(await LastUsedAsync(owner) > first.AddDays(88));

        Clock.Advance(TimeSpan.FromDays(91));
        Assert.Equal(HttpStatusCode.Unauthorized, (await AsDeviceAsync(key, HttpMethod.Get, "/api/library")).StatusCode);
        Assert.Equal(0, (await ListAsync(owner)).GetArrayLength());
    }

    [Fact]
    public async Task Each_person_sees_and_unlinks_only_their_pcs()
    {
        var (owner, other) = await SeedUsersAsync();
        var key = await PairAsync(owner, "Desk");
        var second = await PairAsync(owner, "Handheld");
        await PairAsync(other, "Foreign");
        var devices = await ListAsync(owner);
        Assert.Equal(["Desk", "Handheld"], devices.EnumerateArray().Select(device => device.GetProperty("name").GetString()).Order());
        var desk = devices.EnumerateArray().Single(device => device.GetProperty("name").GetString() == "Desk");
        Assert.Equal(["createdAt", "id", "lastUsedAt", "name", "platform"], desk.EnumerateObject().Select(property => property.Name).Order());
        var id = desk.GetProperty("id").GetInt32();

        await AssertProblemAsync(await SendAsync(other, HttpMethod.Delete, $"/api/devices/{id}"), HttpStatusCode.NotFound, "device_not_found");
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Delete, $"/api/devices/{id}")).StatusCode);

        Assert.Equal(HttpStatusCode.Unauthorized, (await AsDeviceAsync(key, HttpMethod.Get, "/api/library")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(owner, HttpMethod.Get, "/api/devices/current")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AsDeviceAsync(second, HttpMethod.Delete, "/api/devices/current")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await AsDeviceAsync(second, HttpMethod.Get, "/api/devices/current")).StatusCode);
        Assert.Equal(0, (await ListAsync(owner)).GetArrayLength());
        Assert.Equal(1, (await ListAsync(other)).GetArrayLength());
    }

    [Fact]
    public async Task No_new_codes_while_a_thousand_are_waiting()
    {
        await using var context = CreateContext();
        await context.Database.ExecuteSqlRawAsync(
            """
            DELETE FROM "DevicePairings";
            INSERT INTO "DevicePairings" ("DeviceCodeHash", "UserCodeHash", "Name", "Platform", "CreatedAt", "ExpiresAt", "IsDenied")
            SELECT 'd' || number, 'u' || number, 'PC', 'linux', now(), now() + interval '10 minutes', false
            FROM generate_series(1, 1000) AS number
            """, Token);

        await AssertProblemAsync(
            await SendAsync(null, HttpMethod.Post, Pairings, new { name = "PC", platform = "linux" }),
            HttpStatusCode.ServiceUnavailable, "pairing_unavailable");

        // Expired ones are removed, so they make room.
        Clock.Advance(TimeSpan.FromMinutes(11));
        await StartPairingAsync();
        Assert.Equal(1, await context.Database.SqlQueryRaw<int>("""SELECT count(*)::int AS "Value" FROM "DevicePairings" """).SingleAsync(Token));
    }

    [Fact]
    public async Task Codes_are_limited_by_the_minute()
    {
        var (owner, other) = await SeedUsersAsync();
        for (var attempt = 0; attempt < 10; attempt++)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(owner, HttpMethod.Get, $"{Pairings}/BBBB-BBB{(attempt < 5 ? 'B' : 'C')}")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await SendAsync(owner, HttpMethod.Post, $"{Pairings}/BBBB-BBBB/approve")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(other, HttpMethod.Get, $"{Pairings}/BBBB-BBBB")).StatusCode);

        for (var attempt = 0; attempt < 20; attempt++)
        {
            await StartPairingAsync();
        }

        var refused = await SendAsync(null, HttpMethod.Post, Pairings, new { name = "PC", platform = "linux" });
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);

        for (var attempt = 0; attempt < 120; attempt++)
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await RedeemAsync("unknown")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await RedeemAsync("unknown")).StatusCode);
    }

    [Fact]
    public async Task Anonymizing_the_account_removes_its_pcs()
    {
        var (owner, other) = await SeedUsersAsync();
        await PairAsync(owner);
        await PairAsync(other);
        var (_, userCode) = await StartPairingAsync();
        await SendAsync(owner, HttpMethod.Post, $"{Pairings}/{userCode}/approve");
        var now = DateTime.UtcNow;
        await using var context = CreateContext();
        await context.Database.ExecuteSqlAsync(
            $"""UPDATE "Users" SET "isActive" = false, "DeactivatedAt" = {now.AddDays(-31)} WHERE "Id" = {owner.Id}""", Token);
        using var scope = Services.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IAccountAnonymizer>().AnonymizeExpiredAccountsAsync(now, Token);

        var left = await context.Database.SqlQuery<int>(
            $"""
            SELECT (SELECT count(*) FROM "Devices" WHERE "UserId" = {owner.Id})::int
                + (SELECT count(*) FROM "DevicePairings" WHERE "UserId" = {owner.Id})::int AS "Value"
            """).SingleAsync(Token);
        Assert.Equal(0, left);
        Assert.Equal(1, (await ListAsync(other)).GetArrayLength());
    }

    private async Task<JsonElement> ListAsync(User user) => await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/devices"));

    private async Task<DateTime> LastUsedAsync(User user) => (await ListAsync(user))[0].GetProperty("lastUsedAt").GetDateTime();
}
