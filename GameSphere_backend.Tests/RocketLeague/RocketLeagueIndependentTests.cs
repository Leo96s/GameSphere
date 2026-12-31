#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Data;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.RocketLeague;
using Microsoft.AspNetCore.Mvc;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.RocketLeague;

public abstract class RocketLeagueTestBase(PostgreSqlFixture database) : DeviceTestBase(database)
{
    protected DateTime Now => Clock.GetUtcNow().UtcDateTime;

    protected void Wait(int minutes) => Clock.Advance(TimeSpan.FromMinutes(minutes));

    protected static string MatchPath(int game, Guid match) => $"/api/library/{game}/matches/{match}";

    protected static string CareerPath(int game) => $"/api/library/{game}/career";

    /// <summary>A match with every field that the server takes.</summary>
    protected Dictionary<string, object?> Body(params (string Name, object? Value)[] changes)
    {
        var body = new Dictionary<string, object?> { ["endedAt"] = Now, ["won"] = false };
        foreach (var (name, value) in changes)
        {
            body[name] = value;
        }

        return body;
    }

    protected async Task<JsonElement> SendMatchAsync(string key, int game, params (string Name, object? Value)[] changes) =>
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()), Body(changes)));

    protected async Task<JsonElement> TotalsAsync(User user, int game) =>
        (await GameAsync(user, game)).GetProperty("rocketLeague").GetProperty("totals");

    protected async Task<int> MatchCountAsync(int game)
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await context.RocketLeagueMatches.CountAsync(found => found.LibraryEntryId == game, Token);
    }

    protected async Task LinkToCatalogAsync(int game)
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (!await context.CatalogGames.AnyAsync(known => known.Id == 11198, Token))
        {
            context.CatalogGames.Add(new CatalogGame { Id = 11198, RefreshedAt = Now, IsEndless = true });
            await context.SaveChangesAsync(Token);
        }

        await context.LibraryEntries.Where(entry => entry.Id == game)
            .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.CatalogGameId, 11198), Token);
    }

    protected async Task<(User Owner, int Game, string Key)> ArrangeAsync()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Rocket League");
        await LinkToCatalogAsync(game);
        return (owner, game, await PairAsync(owner));
    }

    protected static List<(string Metric, long Target)> Unlocked(JsonElement answer) =>
        answer.GetProperty("unlocked").EnumerateArray()
            .Select(item => (item.GetProperty("metric").GetString()!, item.GetProperty("target").GetInt64())).ToList();

    protected async Task<List<(string Metric, long Target)>> DoneAsync(User user, int game) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}/achievements"))).GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("earnedAt").ValueKind == JsonValueKind.String)
            .Select(item => (item.GetProperty("metric").GetString()!, item.GetProperty("target").GetInt64())).ToList();
}

/// <summary>The limits of each field, the dates, and who can send.</summary>
public sealed class RocketLeagueLimitTests(PostgreSqlFixture database) : RocketLeagueTestBase(database), IClassFixture<PostgreSqlFixture>
{
    [Theory]
    [InlineData("goals", 100)]
    [InlineData("shots", 200)]
    [InlineData("assists", 100)]
    [InlineData("saves", 200)]
    [InlineData("demos", 200)]
    [InlineData("touches", 5000)]
    [InlineData("score", 20_000)]
    [InlineData("playlist", 10_000)]
    public async Task Each_field_of_a_match_stops_at_its_maximum(string field, int most)
    {
        var (_, game, key) = await ArrangeAsync();

        foreach (var (value, status) in new[] { (most, HttpStatusCode.OK), (most + 1, HttpStatusCode.BadRequest), (-1, HttpStatusCode.BadRequest), (0, HttpStatusCode.OK) })
        {
            var answer = await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()), Body((field, value)));
            Assert.True(status == answer.StatusCode, $"{field}={value}: {(int)answer.StatusCode}");
        }

        Assert.Equal(2, await MatchCountAsync(game));
    }

    [Theory]
    [InlineData("wins")]
    [InlineData("goals")]
    [InlineData("mvps")]
    [InlineData("saves")]
    [InlineData("shots")]
    [InlineData("assists")]
    public async Task Each_typed_total_goes_from_zero_to_a_million(string field)
    {
        var (owner, game, _) = await ArrangeAsync();

        foreach (var (value, status) in new[] { (0, HttpStatusCode.OK), (1_000_000, HttpStatusCode.OK), (1_000_001, HttpStatusCode.BadRequest), (-1, HttpStatusCode.BadRequest) })
        {
            var answer = await SendAsync(owner, HttpMethod.Put, CareerPath(game), new Dictionary<string, int> { [field] = value });
            Assert.True(status == answer.StatusCode, $"{field}={value}: {(int)answer.StatusCode}");
        }

        Assert.Equal(1_000_000, (await TotalsAsync(owner, game)).GetProperty(field).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task The_end_can_be_five_minutes_ahead_and_ninety_days_old()
    {
        var (_, game, key) = await ArrangeAsync();

        foreach (var (ago, status) in new (TimeSpan, HttpStatusCode)[]
        {
            (-TimeSpan.FromSeconds(290), HttpStatusCode.OK),
            (-TimeSpan.FromSeconds(320), HttpStatusCode.BadRequest),
            (TimeSpan.FromDays(90) - TimeSpan.FromMinutes(1), HttpStatusCode.OK),
            (TimeSpan.FromDays(90) + TimeSpan.FromMinutes(1), HttpStatusCode.BadRequest),
        })
        {
            var answer = await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()), Body(("endedAt", Now - ago)));
            Assert.True(status == answer.StatusCode, $"{ago}: {(int)answer.StatusCode}");
        }

        // With an offset, it is the same moment.
        var offset = new DateTimeOffset(Now, TimeSpan.Zero).ToOffset(TimeSpan.FromHours(10));
        Assert.Equal(HttpStatusCode.OK,
            (await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()), Body(("endedAt", offset)))).StatusCode);
    }

    [Theory]
    [InlineData("""{"won":true}""")]
    [InlineData("""{"endedAt":"2026-12-31T10:00:00Z"}""")]
    [InlineData("""{"endedAt":"yesterday","won":true}""")]
    [InlineData("not json")]
    public async Task A_body_without_the_end_or_the_result_is_refused(string body)
    {
        var (_, game, key) = await ArrangeAsync();

        var answer = await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()),
            new StringContent(body, Encoding.UTF8, "application/json"));

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Equal(0, await MatchCountAsync(game));
    }

    [Fact]
    public async Task A_large_body_is_refused_and_unknown_fields_are_ignored()
    {
        var (owner, game, key) = await ArrangeAsync();

        // The server of the tests does not apply the limit of the body, so it is read from the routes.
        var limits = typeof(RocketLeagueController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(method => method.GetCustomAttributesData().Single(found => found.AttributeType == typeof(RequestSizeLimitAttribute)))
            .Select(found => (long)found.ConstructorArguments[0].Value!).ToList();
        Assert.Equal([4096L, 4096L], limits);
        var unknown = await SendMatchAsync(key, game, ("goals", 1), ("playerName", "Somebody"), ("wins", 500),
            ("feats", new Dictionary<string, int> { ["Invented"] = 1000, ["Win"] = 1, ["Goal"] = 1 }));

        Assert.Equal(1, await MatchCountAsync(game));
        Assert.Equal(0, (await TotalsAsync(owner, game)).GetProperty("wins").GetProperty("total").GetInt32());
        Assert.DoesNotContain(Unlocked(unknown), item => item.Metric == "rl:wins");
    }

    [Fact]
    public async Task Each_feat_has_a_maximum_for_the_match()
    {
        var (owner, game, key) = await ArrangeAsync();

        await SendMatchAsync(key, game, ("won", true), ("overtime", true), ("goals", 3), ("saves", 2),
            ("feats", new Dictionary<string, int> { ["MVP"] = 2, ["HatTrick"] = 2, ["EpicSave"] = 2, ["AerialGoal"] = 4, ["OvertimeGoal"] = 2, ["BicycleHit"] = -5 }));

        var totals = await TotalsAsync(owner, game);
        Assert.Equal(0, totals.GetProperty("mvps").GetProperty("total").GetInt32());
        Assert.Equal(0, totals.GetProperty("hatTricks").GetProperty("total").GetInt32());
        Assert.Equal(2, totals.GetProperty("epicSaves").GetProperty("total").GetInt32());
        var done = await DoneAsync(owner, game);
        Assert.DoesNotContain(done, item => item.Metric is "rl:aerialGoals" or "rl:overtimeGoals" or "rl:bicycleHits");
    }

    [Fact]
    public async Task Only_the_owner_reads_and_types_and_nobody_without_a_session_or_a_key()
    {
        var (owner, other) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Rocket League");
        await LinkToCatalogAsync(game);
        var strangerKey = await PairAsync(other);

        await AssertProblemAsync(await SendAsync(other, HttpMethod.Put, CareerPath(game), new { wins = 1 }),
            HttpStatusCode.NotFound, "game_not_found");
        await AssertProblemAsync(await AsDeviceAsync(strangerKey, HttpMethod.Put, CareerPath(game), new { wins = 1 }),
            HttpStatusCode.NotFound, "game_not_found");
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(other, HttpMethod.Get, $"/api/library/{game}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SendAsync(null, HttpMethod.Put, CareerPath(game), new { wins = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await SendAsync(null, HttpMethod.Put, MatchPath(game, Guid.NewGuid()), Body())).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await AsDeviceAsync("made-up-key", HttpMethod.Put, MatchPath(game, Guid.NewGuid()), Body())).StatusCode);
    }

    [Fact]
    public async Task Too_many_requests_are_limited()
    {
        var (owner, game, _) = await ArrangeAsync();
        var statuses = new List<HttpStatusCode>();

        for (var i = 0; i < 65; i++)
        {
            statuses.Add((await SendAsync(owner, HttpMethod.Put, CareerPath(game), new { })).StatusCode);
        }

        Assert.Contains(HttpStatusCode.TooManyRequests, statuses);
    }
}

/// <summary>Typed totals against matches, the same game twice, and sends at the same time.</summary>
public sealed class RocketLeagueTotalsIndependentTests(PostgreSqlFixture database) : RocketLeagueTestBase(database), IClassFixture<PostgreSqlFixture>
{
    [Fact]
    public async Task A_match_that_ended_before_the_typed_number_and_arrives_later_is_not_added()
    {
        var (owner, game, key) = await ArrangeAsync();
        var before = Now;
        Wait(10);
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, CareerPath(game), new { wins = 10, goals = 20 }));
        Wait(1);

        await SendMatchAsync(key, game, ("endedAt", before), ("won", true), ("goals", 4));

        var totals = await TotalsAsync(owner, game);
        Assert.Equal(10, totals.GetProperty("wins").GetProperty("total").GetInt32());
        Assert.Equal(20, totals.GetProperty("goals").GetProperty("total").GetInt32());
        Assert.Equal(4, totals.GetProperty("goals").GetProperty("matches").GetInt32());
    }

    [Fact]
    public async Task Each_total_has_its_date_and_deleting_one_goes_back_to_matches_only_there()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SendMatchAsync(key, game, ("won", true), ("goals", 2), ("assists", 1), ("demos", 3));
        Wait(5);
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, CareerPath(game), new { wins = 100, goals = 100, demos = 999 }));
        Wait(5);
        await SendMatchAsync(key, game, ("won", true), ("goals", 3));
        Wait(5);
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, CareerPath(game), new { wins = 100, assists = 7 }));

        var totals = await TotalsAsync(owner, game);

        Assert.Equal(101, totals.GetProperty("wins").GetProperty("total").GetInt32());
        Assert.Equal(5, totals.GetProperty("goals").GetProperty("total").GetInt32());
        Assert.Equal(JsonValueKind.Null, totals.GetProperty("goals").GetProperty("written").ValueKind);
        Assert.Equal(7, totals.GetProperty("assists").GetProperty("total").GetInt32());
        Assert.Equal(3, totals.GetProperty("demos").GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task A_lower_typed_total_keeps_what_all_the_matches_prove_and_loses_the_rest()
    {
        var (owner, game, key) = await ArrangeAsync();
        for (var i = 0; i < 10; i++)
        {
            await SendMatchAsync(key, game, ("won", true));
        }

        Wait(5);
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, CareerPath(game), new { wins = 100 }));
        var high = await DoneAsync(owner, game);
        Assert.Contains(("rl:wins", 100L), high);

        await ReadAsync(await SendAsync(owner, HttpMethod.Put, CareerPath(game), new { wins = 1 }));

        var done = await DoneAsync(owner, game);
        Assert.Contains(("rl:wins", 10L), done);
        Assert.DoesNotContain(("rl:wins", 50L), done);
        Assert.DoesNotContain(("rl:wins", 100L), done);
    }

    [Fact]
    public async Task The_same_game_twice_in_the_library_gives_the_xp_once()
    {
        var (owner, game, key) = await ArrangeAsync();
        var match = Guid.NewGuid();
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, match), Body(("won", true), ("goals", 3))));
        var once = await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/progress"));
        var copy = await CreateGameAsync(owner, "Rocket League copy");
        await LinkToCatalogAsync(copy);

        var second = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(copy, match), Body(("won", true), ("goals", 3))));
        var twice = await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library/progress"));

        Assert.NotEmpty(Unlocked(second));
        Assert.True(once.GetProperty("xp").GetInt64() > 0);
        Assert.Equal(once.GetProperty("xp").GetInt64(), twice.GetProperty("xp").GetInt64());
        Assert.Equal(once.GetProperty("completed").GetInt32(), twice.GetProperty("completed").GetInt32());
    }

    [Fact]
    public async Task Different_matches_at_the_same_time_all_count_and_each_goal_is_given_once()
    {
        var (owner, game, key) = await ArrangeAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 10)
            .Select(_ => SendMatchAsync(key, game, ("won", true), ("goals", 3))));

        var unlocked = answers.SelectMany(Unlocked).ToList();
        Assert.Equal(unlocked.Count, unlocked.Distinct().Count());
        Assert.Contains(("rl:wins", 10L), unlocked);
        Assert.Contains(("rl:goals", 25L), unlocked);
        Assert.Equal(10, await MatchCountAsync(game));
        Assert.Equal(30, (await TotalsAsync(owner, game)).GetProperty("goals").GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task A_career_and_a_match_at_the_same_time_do_not_fail()
    {
        var (owner, game, key) = await ArrangeAsync();

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => i % 2 == 0
            ? SendAsync(owner, HttpMethod.Put, CareerPath(game), new { wins = 50 })
            : AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()), Body(("won", true)))));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.StatusCode));
        var done = await DoneAsync(owner, game);
        Assert.Equal(done.Count, done.Distinct().Count());
        Assert.Contains(("rl:wins", 50L), done);
    }
}

/// <summary>Forward and back with data, on a database of its own.</summary>
public sealed class RocketLeagueMigrationTests(PostgreSqlFixture database) : RocketLeagueTestBase(database), IClassFixture<PostgreSqlFixture>
{
    [Fact]
    public async Task Down_drops_only_the_two_tables_and_up_applies_again()
    {
        var (owner, game, key) = await ArrangeAsync();
        await SendMatchAsync(key, game, ("won", true), ("goals", 3));
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, CareerPath(game), new { wins = 5 }));

        await using var context = CreateContext();
        var earned = await context.EarnedAchievements.CountAsync(found => found.LibraryEntryId == game, Token);
        Assert.True(earned > 0);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("AddStoryAchievements", Token);

        var tables = await context.Database
            .SqlQuery<string>($"""SELECT table_name AS "Value" FROM information_schema.tables WHERE table_name LIKE 'RocketLeague%'""")
            .ToListAsync(Token);
        Assert.Empty(tables);
        Assert.Equal(earned, await context.EarnedAchievements.CountAsync(found => found.LibraryEntryId == game, Token));
        Assert.True(await context.LibraryEntries.AnyAsync(entry => entry.Id == game, Token));

        await migrator.MigrateAsync(cancellationToken: Token);

        Assert.Empty(await context.Database.GetPendingMigrationsAsync(Token));
        Assert.Empty(await context.RocketLeagueMatches.ToListAsync(Token));
        // The server works again with what stayed.
        await SendMatchAsync(key, game, ("won", true));
        Assert.Equal(1, await MatchCountAsync(game));
    }
}
