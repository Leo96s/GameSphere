using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Catalog;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Steam;

/// <summary>Criteria 178 on: official achievements of games that are not in the account, with the proof of a PC.</summary>
public sealed class SteamRecordTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const string Title = "Made Up Game";
    private const long Unlocked = 1_600_000_000;
    private static int _last = 900_000;
    private readonly int _catalogId = Interlocked.Add(ref _last, 10);

    private int App => _catalogId + 1;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.Remove(services.Single(service => service.ImplementationType == typeof(SteamAchievementsWorker)));
        base.ConfigureServices(services);
    }

    [Fact]
    public async Task Without_proof_nothing_shows_and_one_earned_opens_the_whole_list()
    {
        var (owner, game, key) = await ArrangeAsync();

        var empty = await SendRecordAsync(key, game, "nothing-known");
        Assert.Equal(1, empty.GetProperty("ignored").GetInt32());
        Assert.Empty(await SteamItemsAsync(owner, game));
        // Of the hours, which every game has.
        var hours = (await GameAsync(owner, game)).GetProperty("progress").GetProperty("total").GetInt32();

        var answer = await SendRecordAsync(key, game, "a", "zzz");

        Assert.Equal(1, answer.GetProperty("ignored").GetInt32());
        var earned = Assert.Single(answer.GetProperty("earned").EnumerateArray());
        Assert.Equal("app", earned.GetProperty("source").GetString());
        var list = await ListAsync(owner, game);
        Assert.True(list.GetProperty("isOutsideSteamAccount").GetBoolean());
        var items = await SteamItemsAsync(owner, game);
        Assert.Equal(["done", "locked"], items.Select(item => item.GetProperty("state").GetString()));
        Assert.Equal("app", items[0].GetProperty("source").GetString());
        var progress = (await GameAsync(owner, game)).GetProperty("progress");
        Assert.Equal((1, hours + 2), (progress.GetProperty("completed").GetInt32(), progress.GetProperty("total").GetInt32()));
        Assert.Equal(50, await XpAsync(owner));
    }

    [Fact]
    public async Task Repeating_and_sending_at_the_same_time_pays_once_and_nothing_is_taken_back()
    {
        var (owner, game, key) = await ArrangeAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => SendRecordAsync(key, game, "a")));
        await SendRecordAsync(key, game);

        Assert.Equal(1, answers.Sum(answer => answer.GetProperty("earned").GetArrayLength()));
        Assert.Equal(50, await XpAsync(owner));
        Assert.Equal(2, (await SteamItemsAsync(owner, game)).Count);
    }

    [Fact]
    public async Task Dates_out_of_range_become_the_time_of_sending()
    {
        var (_, game, key) = await ArrangeAsync();

        var answer = await ReadAsync(await PutAsync(key, game, new
        {
            steamAppId = App,
            achievements = new object[] { new { name = "a", unlockedAt = "2001-01-01T00:00:00Z" }, new { name = "b", unlockedAt = "2999-01-01T00:00:00Z" } },
        }));

        Assert.All(answer.GetProperty("earned").EnumerateArray(), item =>
            Assert.Equal(Clock.GetUtcNow().UtcDateTime, item.GetProperty("earnedAt").GetDateTime().ToUniversalTime(), TimeSpan.FromSeconds(1)));
    }

    [Fact]
    public async Task Only_the_game_of_the_entry_and_of_its_owner_is_accepted()
    {
        var (owner, game, key) = await ArrangeAsync();
        var (other, _) = await SeedUsersAsync();
        var foreign = await CreateGameAsync(other, "Theirs");
        var byHand = await CreateGameAsync(owner, "Typed");

        await AssertProblemAsync(await PutAsync(key, foreign, Record("a")), HttpStatusCode.NotFound, "game_not_found");
        await AssertProblemAsync(await PutAsync(key, byHand, Record("a")), HttpStatusCode.BadRequest, "steam_app_mismatch");
        await AssertProblemAsync(
            await PutAsync(key, game, new { steamAppId = App + 1, achievements = Array.Empty<object>() }),
            HttpStatusCode.BadRequest, "steam_app_mismatch");
        foreach (var body in new object[]
        {
            new { steamAppId = App },
            new { steamAppId = 0, achievements = Array.Empty<object>() },
            Record(Enumerable.Range(0, 501).Select(number => $"n{number}").ToArray()),
            Record(new string('x', 129)),
        })
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await PutAsync(key, game, body)).StatusCode);
        }
    }

    [Fact]
    public async Task Steam_wins_the_date_and_unlinking_takes_only_what_steam_gave()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SendRecordAsync(key, game, "a", "b");
        await LinkSteamAsync(owner);
        Steam.Games = [(App, Title, 5)];
        Steam.Unlocked[(SteamId, App)] = new() { ["a"] = Unlocked };
        await SyncAndReadAsync(owner);

        var items = await SteamItemsAsync(owner, game);
        Assert.Equal(["steam", "app"], items.Select(item => item.GetProperty("source").GetString()));
        Assert.Equal(DateTime.UnixEpoch.AddSeconds(Unlocked), items[0].GetProperty("earnedAt").GetDateTime().ToUniversalTime());
        Assert.False((await ListAsync(owner, game)).GetProperty("isOutsideSteamAccount").GetBoolean());

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Delete, "/api/steam")).StatusCode);

        // The proof stays, so the list stays, with only what Steam gave taken out.
        Assert.Equal(["locked", "done"], (await SteamItemsAsync(owner, game)).Select(item => item.GetProperty("state").GetString()));
    }

    [Fact]
    public async Task The_account_decides_and_a_private_reading_changes_nothing()
    {
        var (owner, game, key) = await ArrangeAsync();
        await LinkSteamAsync(owner);
        await using (var context = CreateContext())
        {
            await context.LibraryEntries.Where(entry => entry.Id == game)
                .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.SteamAppId, App), Token);
        }

        // The set of the game is read when a record comes.
        await SendRecordAsync(key, game);
        // Not known yet: as before, the whole list of a linked account.
        Assert.Equal(2, (await SteamItemsAsync(owner, game)).Count);

        Steam.Games = [];
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        Assert.Equal(2, (await SteamItemsAsync(owner, game)).Count);

        Steam.Games = [(App + 5, "Another", 5)];
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        Assert.Empty(await SteamItemsAsync(owner, game));
    }

    [Fact]
    public async Task One_earned_of_steam_makes_it_a_game_of_the_account()
    {
        var (owner, game, key) = await ArrangeAsync();
        await LinkSteamAsync(owner);
        await SendRecordAsync(key, game);
        Steam.Games = [(App, Title, 5)];
        Steam.Unlocked[(SteamId, App)] = new() { ["a"] = Unlocked };
        await SyncAndReadAsync(owner);

        // Shared by a family, given back or free: it leaves the list of the account, and Steam still answers for it.
        Steam.Games = [(App + 5, "Another", 5)];
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));

        Assert.Equal(2, (await SteamItemsAsync(owner, game)).Count);
        var list = await ListAsync(owner, game);
        Assert.False(list.GetProperty("isOutsideSteamAccount").GetBoolean());
    }

    [Fact]
    public async Task One_given_by_the_app_brings_the_whole_list()
    {
        var (owner, game, key) = await ArrangeAsync();

        await SendRecordAsync(key, game, "a");

        Assert.Equal(2, (await SteamItemsAsync(owner, game)).Count);
        Assert.False((await ListAsync(owner, game)).TryGetProperty("isPartial", out _));
        Assert.False((await GameAsync(owner, game)).GetProperty("progress").TryGetProperty("isPartial", out _));
    }

    [Fact]
    public async Task A_null_item_is_a_bad_request()
    {
        var (_, game, key) = await ArrangeAsync();

        var answer = await PutAsync(key, game, new { steamAppId = App, achievements = new object?[] { new { name = "a" }, null } });

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
    }

    [Fact]
    public async Task A_sending_with_no_official_name_gives_no_number_and_changes_nothing()
    {
        var (owner, game, key) = await ArrangeAsync();
        await LinkSteamAsync(owner);

        await SendRecordAsync(key, game, "zzz");
        await SendRecordAsync(key, game);

        Assert.Empty(await SteamItemsAsync(owner, game));
        await using var context = CreateContext();
        Assert.Null((await context.LibraryEntries.SingleAsync(entry => entry.Id == game, Token)).SteamAppId);
    }

    [Fact]
    public async Task A_hidden_one_stays_hidden_until_the_record_gives_it()
    {
        var (owner, game, key) = await ArrangeAsync();
        Steam.Achievements[App] = [new("a", 60), new("b", 60, IsHidden: true)];

        await SendRecordAsync(key, game, "a");
        var hidden = (await SteamItemsAsync(owner, game))[1].GetProperty("steam");
        Assert.All(new[] { "name", "description", "iconUrl" }, name => Assert.Equal(JsonValueKind.Null, hidden.GetProperty(name).ValueKind));

        var answer = await SendRecordAsync(key, game, "b");
        Assert.Equal(JsonValueKind.Object, Assert.Single(answer.GetProperty("earned").EnumerateArray()).GetProperty("steam").GetProperty("name").ValueKind);
    }

    // What a person does not see neither counts for a finished game nor keeps it from being one.
    [Fact]
    public async Task A_hidden_list_does_not_change_the_medals()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SendRecordAsync(key, game, "zzz");
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours", new { minutes = 6_000_000 }));
        var progress = (await GameAsync(owner, game)).GetProperty("progress");
        Assert.Equal(progress.GetProperty("total").GetInt32(), progress.GetProperty("completed").GetInt32());
        var before = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/medals"))).GetRawText();

        await using (var context = CreateContext())
        {
            await context.LibraryEntries.Where(entry => entry.Id == game)
                .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.SteamAppId, App), Token);
        }

        Assert.Empty(await SteamItemsAsync(owner, game));
        Assert.Equal(before, (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/medals"))).GetRawText());
    }

    private async Task<(User Owner, int Game, string Key)> ArrangeAsync()
    {
        var (owner, _) = await SeedUsersAsync();
        Igdb.Games = $$$"""[{"id":{{{_catalogId}}},"name":"{{{Title}}}"}]""";
        var created = await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/library", new { title = Title, catalogId = _catalogId }));
        Igdb.ExternalGames = $$$"""[{"uid":"{{{App}}}","game":{"id":{{{_catalogId}}},"name":"{{{Title}}}"}}]""";
        Steam.Achievements[App] = [new("a", 60), new("b", 60)];
        return (owner, created.GetProperty("id").GetInt32(), await PairAsync(owner));
    }

    private object Record(params string[] names) => new { steamAppId = App, achievements = names.Select(name => new { name }).ToArray() };

    private Task<HttpResponseMessage> PutAsync(string key, int game, object body) =>
        AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/steam-record", body);

    private async Task<JsonElement> SendRecordAsync(string key, int game, params string[] names) =>
        await ReadAsync(await PutAsync(key, game, Record(names)));

    private async Task<JsonElement> ListAsync(User user, int game) =>
        await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}/achievements"));

    private async Task<List<JsonElement>> SteamItemsAsync(User user, int game) =>
        (await ListAsync(user, game)).GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("metric").GetString() == "steam").ToList();

    private async Task<long> XpAsync(User user) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/library/progress"))).GetProperty("xp").GetInt64();

    private async Task SyncAndReadAsync(User user)
    {
        await ReadAsync(await SendAsync(user, HttpMethod.Post, "/api/steam/sync"));
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SteamAchievementReader>().ReadUserAsync(user.Id, Token);
    }
}

/// <summary>A site without a Steam key has no record to take.</summary>
public sealed class SteamRecordWithoutKeyTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    protected override void ConfigureServices(IServiceCollection services)
    {
        base.ConfigureServices(services);
        services.Configure<SteamOptions>(options => options.ApiKey = "");
    }

    [Fact]
    public async Task The_record_is_refused_and_the_rest_goes_on()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Made up");
        var key = await PairAsync(owner);

        await AssertProblemAsync(
            await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/steam-record", new { steamAppId = 5, achievements = Array.Empty<object>() }),
            HttpStatusCode.ServiceUnavailable, "steam_unavailable");

        Assert.Empty(Steam.Requests);
        await ReadAsync(await SendAsync(owner, HttpMethod.Get, $"/api/library/{game}/achievements"));
    }
}
