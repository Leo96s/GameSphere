#nullable enable

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Achievements;

/// <summary>The position of a goal among those of the same measure of its game, the same in every answer.</summary>
public sealed class AchievementPositionTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const int RocketLeague = 11198;

    private DateTime Now => Clock.GetUtcNow().UtcDateTime;

    [Fact]
    public async Task Holes_in_the_tiers_do_not_show_in_the_position()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Position Holes");
        await SeedGoalsAsync("Position Holes", "made-up", (9, 900), (2, 20), (5, 50));

        var list = await ListAsync(owner, game, "made-up");

        Assert.Equal([(20L, 1, 3), (50L, 2, 3), (900L, 3, 3)], list.Select(Place).Order());
    }

    [Fact]
    public async Task A_goal_that_went_away_between_two_reads_has_no_position_and_does_not_stop_the_answer()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Position Gone");
        var gone = new GameAchievement { Id = int.MaxValue, GameKey = "position gone", Metric = "made-up", Tier = 1, Target = 5 };
        await using var context = CreateContext();

        var position = await AchievementPositions.ReadAsync(context, [(game, gone)], Token);

        Assert.Equal(new AchievementPosition(0, 0), position(game, gone));
    }

    [Fact]
    public async Task A_goal_that_steam_repeats_counts_only_once_earned_and_the_official_ones_are_alone()
    {
        const int app = 881_001;
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Position Repeats");
        var goals = await SeedGoalsAsync("Position Repeats", "made-up", (1, 10), (2, 20), (3, 30));
        await using (var context = CreateContext())
        {
            foreach (var (name, tier) in new[] { ("a", 1), ("b", 2) })
            {
                context.Add(new SteamAchievement
                {
                    AppId = app, ApiName = name, NamePt = name, NameEn = name,
                    GameAchievement = new GameAchievement
                    {
                        GameKey = SteamAchievementSets.KeyOf(app), Metric = SteamAchievementSets.Metric, Tier = tier, Target = 1,
                        Difficulty = AchievementDifficulty.Easy,
                    },
                });
            }

            context.Add(new SteamRepeat { AppId = app, GameAchievementId = goals[1] });
            await context.SaveChangesAsync(Token);
            await context.LibraryEntries.Where(entry => entry.Id == game).ExecuteUpdateAsync(
                set => set.SetProperty(entry => entry.SteamAppId, app).SetProperty(entry => entry.HasSteamRecord, true), Token);
        }

        Assert.Equal([(10L, 1, 2), (30L, 2, 2)], (await ListAsync(owner, game, "made-up")).Select(Place).Order());
        Assert.Equal([(1L, 1, 1), (1L, 1, 1)], (await ListAsync(owner, game, SteamAchievementSets.Metric)).Select(Place));

        await EarnAsync(game, goals[2]);
        Assert.Equal([(30L, 2, 2)], (await RecentAsync(owner)).Select(item => Place(item.GetProperty("achievement"))));

        await EarnAsync(game, goals[1]);
        Assert.Equal([(10L, 1, 3), (20L, 2, 3), (30L, 3, 3)], (await ListAsync(owner, game, "made-up")).Select(Place).Order());
        Assert.Equal([(20L, 2, 3), (30L, 3, 3)], (await RecentAsync(owner)).Select(item => Place(item.GetProperty("achievement"))).Order());
    }

    [Fact]
    public async Task The_last_ones_of_two_games_have_each_their_own_positions()
    {
        var (owner, _) = await SeedUsersAsync();
        var first = await CreateGameAsync(owner, "Position First");
        var second = await CreateGameAsync(owner, "Position Second");
        var firstGoals = await SeedGoalsAsync("Position First", "made-up", (2, 10), (5, 20), (9, 30));
        var secondGoals = await SeedGoalsAsync("Position Second", "made-up", (1, 40), (8, 50));
        await EarnAsync(first, firstGoals[2]);
        await EarnAsync(second, secondGoals[0]);

        var recent = await RecentAsync(owner);

        Assert.Equal(
            [(first, (30L, 3, 3)), (second, (40L, 1, 2))],
            recent.Select(item => (item.GetProperty("gameId").GetInt32(), Place(item.GetProperty("achievement")))).Order());
    }

    [Fact]
    public async Task A_save_tells_the_positions_of_the_goals_that_it_creates_as_the_list_does()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Position Save");
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", owner);
        var part = new ByteArrayContent(Encoding.UTF8.GetBytes("""{"wins":500}"""));
        part.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        request.Content = new MultipartFormDataContent { { part, "file", "save.sav" } };

        var upload = await ReadAsync(await Client.SendAsync(request, Token));

        var unlocked = upload.GetProperty("unlocked").EnumerateArray().ToList();
        Assert.True(unlocked.Count > 1);
        await AssertSameAsListAsync(owner, game, unlocked);
        var goals = (await ListAsync(owner, game, "auto:wins")).OrderBy(item => item.GetProperty("target").GetInt64()).ToList();
        Assert.Equal(Enumerable.Range(1, goals.Count).Select(position => (position, goals.Count)),
            goals.Select(item => (Place(item).Position, Place(item).Positions)));
    }

    [Fact]
    public async Task A_session_tells_the_same_positions_as_the_list()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Position Session");
        var key = await PairAsync(owner);
        var path = $"/api/library/{game}/sessions/{Guid.NewGuid()}";
        var start = Now;
        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, path, new { startedAt = start, minutes = 0 }));
        Clock.Advance(TimeSpan.FromMinutes(3000));

        var answer = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, path, new { startedAt = start, minutes = 3000 }));

        var unlocked = answer.GetProperty("unlocked").EnumerateArray().ToList();
        Assert.True(unlocked.Count > 1);
        Assert.True(Place(unlocked[^1]).Position > 1);
        await AssertSameAsListAsync(owner, game, unlocked);
    }

    [Fact]
    public async Task A_match_and_the_typed_totals_tell_the_same_positions_as_the_list()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Rocket League");
        await using (var context = CreateContext())
        {
            context.CatalogGames.Add(new CatalogGame { Id = RocketLeague, RefreshedAt = Now, IsEndless = true });
            await context.SaveChangesAsync(Token);
            await context.LibraryEntries.Where(entry => entry.Id == game)
                .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.CatalogGameId, RocketLeague), Token);
        }

        var key = await PairAsync(owner);

        var match = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/matches/{Guid.NewGuid()}",
            new { endedAt = Now, won = true, goals = 3 }));
        var career = await ReadAsync(await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/career", new { goals = 1000 }));

        var fromMatch = match.GetProperty("unlocked").EnumerateArray().ToList();
        var fromCareer = career.GetProperty("unlocked").EnumerateArray().ToList();
        Assert.NotEmpty(fromMatch);
        Assert.Contains(fromCareer, item => Place(item).Position > 1);
        await AssertSameAsListAsync(owner, game, [.. fromMatch, .. fromCareer]);
    }

    [Fact]
    public async Task The_record_of_a_PC_gives_official_ones_that_are_alone()
    {
        const int catalog = 881_100;
        const int app = 881_101;
        var (owner, _) = await SeedUsersAsync();
        Igdb.Games = $$$"""[{"id":{{{catalog}}},"name":"Position Record"}]""";
        var created = await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/library", new { title = "Position Record", catalogId = catalog }));
        var game = created.GetProperty("id").GetInt32();
        Igdb.ExternalGames = $$$"""[{"uid":"{{{app}}}","game":{"id":{{{catalog}}},"name":"Position Record"}}]""";
        Steam.Achievements[app] = [new("a", 60), new("b", 60)];
        var key = await PairAsync(owner);

        var answer = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Put, $"/api/library/{game}/steam-record",
            new { steamAppId = app, achievements = new[] { new { name = "a" }, new { name = "b" } } }));

        Assert.Equal([(1L, 1, 1), (1L, 1, 1)], answer.GetProperty("earned").EnumerateArray().Select(Place));
    }

    private static (long Target, int Position, int Positions) Place(JsonElement item) =>
        (item.GetProperty("target").GetInt64(), item.GetProperty("position").GetInt32(), item.GetProperty("positions").GetInt32());

    private async Task AssertSameAsListAsync(User user, int game, List<JsonElement> told)
    {
        var listed = (await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}/achievements")))
            .GetProperty("items").EnumerateArray().ToDictionary(item => item.GetProperty("id").GetInt32(), Place);
        Assert.All(told, item => Assert.Equal(listed[item.GetProperty("id").GetInt32()], Place(item)));
    }

    private async Task<List<JsonElement>> ListAsync(User user, int game, string metric) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}/achievements"))).GetProperty("items")
            .EnumerateArray().Where(item => item.GetProperty("metric").GetString() == metric).ToList();

    private async Task<List<JsonElement>> RecentAsync(User user) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/library/achievements/recent"))).EnumerateArray().ToList();

    /// <returns>The identifiers, in the order given.</returns>
    private async Task<List<int>> SeedGoalsAsync(string title, string metric, params (int Tier, long Target)[] goals)
    {
        var key = Services.GetRequiredService<GameKeys>().FromTitle(title);
        await using var context = CreateContext();
        var stored = goals.Select(goal => new GameAchievement
        {
            GameKey = key, Metric = metric, Tier = goal.Tier, Target = goal.Target, Difficulty = AchievementDifficulty.Easy,
        }).ToList();
        context.GameAchievements.AddRange(stored);
        await context.SaveChangesAsync(Token);
        return stored.Select(goal => goal.Id).ToList();
    }

    private async Task EarnAsync(int game, int goal)
    {
        await using var context = CreateContext();
        context.EarnedAchievements.Add(new EarnedAchievement { LibraryEntryId = game, GameAchievementId = goal, EarnedAt = Now });
        await context.SaveChangesAsync(Token);
    }
}
