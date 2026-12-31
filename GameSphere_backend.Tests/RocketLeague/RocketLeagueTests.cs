#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Data;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Features.Saves.Readers.Automatic;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.RocketLeague;

/// <summary>Matches and typed totals of Rocket League, and the achievements they give.</summary>
public sealed class RocketLeagueTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const int RocketLeague = 11198;

    private DateTime Now => Clock.GetUtcNow().UtcDateTime;

    private void Wait(int minutes) => Clock.Advance(TimeSpan.FromMinutes(minutes));

    [Fact]
    public async Task A_match_counts_once_and_unlocks_its_goals()
    {
        var (owner, game, key) = await ArrangeAsync();
        var match = Guid.NewGuid();
        var body = Match(won: true, goals: 3, feats: new() { ["HatTrick"] = 1, ["SomethingNew"] = 4 });

        var first = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, match), body));
        var again = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, match), Match(won: true, goals: 50)));

        var unlocked = Unlocked(first);
        Assert.Contains(("rl:wins", 1L), unlocked);
        Assert.Contains(("rl:goals", 1L), unlocked);
        Assert.Contains(("rl:hatTricks", 1L), unlocked);
        Assert.Contains(("rl:matchGoals", 3L), unlocked);
        Assert.Empty(Unlocked(again));
        var totals = (await GameAsync(owner, game)).GetProperty("rocketLeague");
        Assert.Equal(3, Total(totals, "goals", "total"));
        Assert.Equal(1, Total(totals, "wins", "matches"));
        Assert.Equal(JsonValueKind.String, totals.GetProperty("lastMatch").GetProperty("endedAt").ValueKind);
    }

    [Fact]
    public async Task A_match_that_was_left_counts_as_not_won_until_its_end_takes_its_place()
    {
        var (owner, game, key) = await ArrangeAsync();
        var match = Guid.NewGuid();
        async Task<JsonElement> SendMatchAsync(bool left, bool won, int goals, int minutes) =>
            await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, match), new
            {
                endedAt = Now.AddMinutes(minutes), won, left, goals, feats = new Dictionary<string, int> { ["MVP"] = 1 },
            }));
        async Task<(int Matches, long Wins, long Goals, long Mvps, bool Left)> SeenAsync()
        {
            var read = (await GameAsync(owner, game)).GetProperty("rocketLeague");
            return (read.GetProperty("matches").GetInt32(), Total(read, "wins", "total"), Total(read, "goals", "total"),
                Total(read, "mvps", "total"), read.GetProperty("lastMatch").GetProperty("left").GetBoolean());
        }

        // Even when it says that it was won.
        await SendMatchAsync(left: true, won: true, goals: 1, minutes: -3);
        Assert.Equal((1, 0, 1, 0, true), await SeenAsync());

        var end = await SendMatchAsync(left: false, won: true, goals: 2, minutes: -5);
        Assert.Contains(("rl:wins", 1L), Unlocked(end));
        Assert.Equal((1, 1, 2, 1, false), await SeenAsync());

        // A late copy of having left changes nothing.
        await SendMatchAsync(left: true, won: false, goals: 9, minutes: -4);
        Assert.Equal((1, 1, 2, 1, false), await SeenAsync());
    }

    [Fact]
    public async Task An_impossible_feat_is_dropped_and_the_match_stays()
    {
        var (owner, game, key) = await ArrangeAsync();

        var answer = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()),
            Match(won: false, goals: 2, feats: new() { ["HatTrick"] = 1, ["MVP"] = 1, ["EpicSave"] = 3 })));

        Assert.DoesNotContain(Unlocked(answer), item => item.Metric is "rl:hatTricks" or "rl:mvps" or "rl:epicSaves");
        var totals = (await GameAsync(owner, game)).GetProperty("rocketLeague");
        Assert.Equal(2, Total(totals, "goals", "total"));
        Assert.Equal(0, Total(totals, "mvps", "total"));
    }

    [Theory]
    [InlineData(10, 1)]
    [InlineData(-91 * 24 * 60, 1)]
    [InlineData(0, 101)]
    [InlineData(0, -1)]
    public async Task A_match_out_of_limits_is_refused(int minutesFromNow, int goals)
    {
        var (_, game, key) = await ArrangeAsync();

        var answer = await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()),
            Match(goals: goals, endedAt: Now.AddMinutes(minutesFromNow)));

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
    }

    [Fact]
    public async Task Only_the_own_Rocket_League_takes_matches()
    {
        var (owner, other) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        var theirs = await CreateGameAsync(other, "Rocket League");
        await LinkToCatalogAsync(theirs);
        var (me, myKey) = (other, await PairAsync(other));
        var plain = await CreateGameAsync(me, "Plain");

        await AssertProblemAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(theirs, Guid.NewGuid()), Match()),
            HttpStatusCode.NotFound, "game_not_found");
        await AssertProblemAsync(await AsDeviceAsync(myKey, HttpMethod.Put, MatchPath(plain, Guid.NewGuid()), Match()),
            HttpStatusCode.BadRequest, "not_rocket_league");
        await AssertProblemAsync(await AsDeviceAsync(myKey, HttpMethod.Put, $"/api/library/{plain}/career", new { wins = 1 }),
            HttpStatusCode.BadRequest, "not_rocket_league");
        Assert.Equal(JsonValueKind.Null, (await GameAsync(me, plain)).GetProperty("rocketLeague").ValueKind);
    }

    [Fact]
    public async Task Typed_totals_take_the_matches_after_them_and_replace_each_other()
    {
        var (owner, game, key) = await ArrangeAsync();
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()), Match(goals: 2, demos: 1)));
        Wait(5);
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/career", new { goals = 100 }));
        Wait(5);
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()), Match(won: true, goals: 4)));

        var totals = (await GameAsync(owner, game)).GetProperty("rocketLeague");

        Assert.Equal(104, Total(totals, "goals", "total"));
        Assert.Equal(100, Total(totals, "goals", "written"));
        Assert.Equal(6, Total(totals, "goals", "matches"));
        Assert.Equal(1, Total(totals, "wins", "total"));
        Assert.Equal(1, Total(totals, "demos", "total"));
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/career", new { goals = 50 }));
        Assert.Equal(50, Total((await GameAsync(owner, game)).GetProperty("rocketLeague"), "goals", "total"));
    }

    [Fact]
    public async Task A_lower_typed_total_takes_back_only_what_no_match_proves()
    {
        var (owner, game, key) = await ArrangeAsync();
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()), Match(goals: 30)));
        Wait(5);

        var high = await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/career", new { goals = 1000 }));
        Assert.Contains(("rl:goals", 1000L), Unlocked(high));
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/career", new { goals = 0 }));

        var done = await DoneAsync(owner, game);
        Assert.Contains(("rl:goals", 25L), done);
        Assert.DoesNotContain(("rl:goals", 100L), done);
        var deleted = await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/career", new { }));
        Assert.Equal(JsonValueKind.Null, deleted.GetProperty("career").GetProperty("totals").GetProperty("goals").GetProperty("written").ValueKind);
    }

    [Fact]
    public async Task Saving_the_form_again_only_dates_the_totals_that_changed()
    {
        var (owner, game, key) = await ArrangeAsync();
        var written = await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/career", new { wins = 10, goals = 100 }));
        var first = written.GetProperty("career").GetProperty("totals").GetProperty("wins").GetProperty("writtenAt").GetDateTime();
        Wait(5);
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()), Match(won: true, goals: 2)));
        Wait(5);
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/career", new { wins = 10, goals = 200 }));

        var totals = (await GameAsync(owner, game)).GetProperty("rocketLeague").GetProperty("totals");

        Assert.Equal(11, totals.GetProperty("wins").GetProperty("total").GetInt32());
        Assert.Equal(200, totals.GetProperty("goals").GetProperty("total").GetInt32());
        Assert.Equal(first, totals.GetProperty("wins").GetProperty("writtenAt").GetDateTime(), TimeSpan.FromMilliseconds(1));
        Assert.True(totals.GetProperty("goals").GetProperty("writtenAt").GetDateTime() >= first.AddMinutes(10));
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/career", new { goals = 200 }));
        var rocket = (await GameAsync(owner, game)).GetProperty("rocketLeague");
        Assert.Equal(1, rocket.GetProperty("totals").GetProperty("wins").GetProperty("total").GetInt32());
        Assert.Equal(1, rocket.GetProperty("matches").GetInt32());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1_000_001)]
    public async Task A_typed_total_out_of_limits_is_refused(int wins)
    {
        var (owner, game, _) = await ArrangeAsync();

        var answer = await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/career", new { wins });

        Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
    }

    [Fact]
    public async Task The_card_counts_the_goals_and_the_same_match_at_once_counts_once()
    {
        var (owner, game, key) = await ArrangeAsync();
        var match = Guid.NewGuid();

        var answers = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(_ => AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, match), Match(won: true, goals: 1))));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.StatusCode));
        var list = await ReadAsync(await SendAsync(owner, HttpMethod.Get, $"/api/library/{game}/achievements"));
        var card = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library"))).GetProperty("items")[0].GetProperty("progress");
        Assert.Equal(2, list.GetProperty("completed").GetInt32());
        Assert.Equal(2, card.GetProperty("completed").GetInt32());
        Assert.Equal(list.GetProperty("total").GetInt32(), card.GetProperty("total").GetInt32());
        Assert.Contains(list.GetProperty("items").EnumerateArray(), item => item.GetProperty("metric").GetString() == "rl:matchGoals");
    }

    [Fact]
    public async Task Removing_the_game_removes_matches_and_totals()
    {
        var (owner, game, key) = await ArrangeAsync();
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, MatchPath(game, Guid.NewGuid()), Match(goals: 1)));
        await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/career", new { wins = 3 }));

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Delete, $"/api/library/{game}")).StatusCode);

        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await context.RocketLeagueMatches.AnyAsync(found => found.LibraryEntryId == game, Token));
        Assert.False(await context.RocketLeagueCareers.AnyAsync(found => found.LibraryEntryId == game, Token));
    }

    private static string MatchPath(int game, Guid match) => $"/api/library/{game}/matches/{match}";

    private object Match(
        bool won = false, int goals = 0, int demos = 0, Dictionary<string, int>? feats = null, DateTime? endedAt = null) =>
        new { endedAt = endedAt ?? Now, won, overtime = false, goals, demos, playlist = 11, feats };

    private static List<(string Metric, long Target)> Unlocked(JsonElement answer) =>
        answer.GetProperty("unlocked").EnumerateArray()
            .Select(item => (item.GetProperty("metric").GetString()!, item.GetProperty("target").GetInt64())).ToList();

    private async Task<List<(string Metric, long Target)>> DoneAsync(User user, int game) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}/achievements"))).GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("earnedAt").ValueKind == JsonValueKind.String)
            .Select(item => (item.GetProperty("metric").GetString()!, item.GetProperty("target").GetInt64())).ToList();

    private static int Total(JsonElement rocketLeague, string name, string part) =>
        rocketLeague.GetProperty("totals").GetProperty(name).GetProperty(part).GetInt32();

    private async Task LinkToCatalogAsync(int game)
    {
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (!await context.CatalogGames.AnyAsync(known => known.Id == RocketLeague, Token))
        {
            context.CatalogGames.Add(new CatalogGame { Id = RocketLeague, RefreshedAt = Now, IsEndless = true });
            await context.SaveChangesAsync(Token);
        }

        await context.LibraryEntries.Where(entry => entry.Id == game)
            .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.CatalogGameId, RocketLeague), Token);
    }

    private async Task<(User Owner, int Game, string Key)> ArrangeAsync()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Rocket League");
        await LinkToCatalogAsync(game);
        return (owner, game, await PairAsync(owner));
    }
}

/// <summary>The goals of Rocket League do not come from saves, so what deals with saves leaves them.</summary>
public sealed class RocketLeagueExclusionTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    [Fact]
    public async Task They_do_not_count_in_the_limit_of_measures_and_stay_on_leaving_the_unknown_game()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Some Game");
        using var scope = Services.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var achievements = scope.ServiceProvider.GetRequiredService<AchievementService>();
        var key = scope.ServiceProvider.GetRequiredService<GameKeys>().FromTitle("Some Game");
        var goal = new GameAchievement { GameKey = key, Metric = "rl:wins", Tier = 1, Target = 1, Difficulty = AchievementDifficulty.Easy };
        context.GameAchievements.Add(goal);
        await context.SaveChangesAsync(Token);
        context.EarnedAchievements.Add(new EarnedAchievement { LibraryEntryId = game, GameAchievementId = goal.Id, EarnedAt = Clock.GetUtcNow().UtcDateTime });
        await context.SaveChangesAsync(Token);
        var entry = await context.LibraryEntries.SingleAsync(found => found.Id == game, Token);
        var reading = new SaveReading(AutomaticReader.Id, null,
            Enumerable.Range(0, CounterVocabulary.MaxPerGame).ToDictionary(index => $"made-up-{index}", _ => 1L));

        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var kept = await achievements.LimitAsync(entry, reading, Token);
        await achievements.LeaveUnknownGameAsync(entry, Token);

        Assert.Equal(CounterVocabulary.MaxPerGame, kept!.Metrics.Count);
        Assert.True(await context.EarnedAchievements.AnyAsync(earned => earned.GameAchievementId == goal.Id, Token));
    }
}
