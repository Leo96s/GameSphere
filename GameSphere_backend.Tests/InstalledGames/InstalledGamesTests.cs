#nullable enable

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Achievements;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Catalog;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameSphere_backend.Tests.InstalledGames;

/// <summary>The games installed in a PC join the library without repeating any.</summary>
public sealed class InstalledGamesTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const string Match = "/api/library/installed/match";
    private const string Import = "/api/library/installed/import";
    private static int _lastCatalogId = 930_000;
    private readonly int _catalogId = Interlocked.Add(ref _lastCatalogId, 10);

    private static string GameJson(int id, string name) =>
        $$$"""{"id":{{{id}}},"name":"{{{name}}}","summary":"About it","genres":[{"name":"Platform"}],"cover":{"image_id":"co{{{id}}}"}}""";

    [Fact]
    public async Task Match_says_what_is_there_and_what_the_catalogue_knows()
    {
        var (owner, _) = await SeedUsersAsync();
        var mine = await CreateGameAsync(owner, "Hades");
        var key = await PairAsync(owner);
        Igdb.ExternalGames = $$"""[{"uid":"504230","game":{{GameJson(_catalogId, "Celeste")}}}]""";
        Igdb.Games = $"[{GameJson(_catalogId + 1, "Hades™")},{GameJson(_catalogId + 2, "Hades II")}]";

        var answer = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Match, new
        {
            games = new object[] { new { title = "Some folder name", steamAppId = 504230 }, new { title = "HADES" } },
        }));

        Assert.Equal(2, answer.GetArrayLength());
        var celeste = answer[0];
        Assert.Equal(JsonValueKind.Null, celeste.GetProperty("gameId").ValueKind);
        Assert.Equal(_catalogId, celeste.GetProperty("match").GetProperty("catalogId").GetInt32());
        Assert.Equal("Celeste", celeste.GetProperty("match").GetProperty("title").GetString());
        Assert.Contains($"co{_catalogId}", celeste.GetProperty("match").GetProperty("coverUrl").GetString());
        Assert.Empty(celeste.GetProperty("candidates").EnumerateArray());
        var hades = answer[1];
        Assert.Equal(mine, hades.GetProperty("gameId").GetInt32());
        Assert.Equal(_catalogId + 1, hades.GetProperty("match").GetProperty("catalogId").GetInt32());
        Assert.Equal(1, await CountGamesAsync(owner));
        Assert.Equal(0, await CountAsync($"""SELECT count(*)::int AS "Value" FROM "CatalogGames" WHERE "Id" >= {_catalogId} AND "Id" < {_catalogId + 10}"""));
    }

    [Fact]
    public async Task Several_equal_titles_are_candidates_and_not_a_match()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        Igdb.Games = "[" + string.Join(',', Enumerable.Range(0, 7).Select(index => GameJson(_catalogId + index, "Doom"))) + "]";

        var answer = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Match, new { games = new[] { new { title = "Doom" } } }));

        Assert.Equal(JsonValueKind.Null, answer[0].GetProperty("match").ValueKind);
        Assert.Equal(5, answer[0].GetProperty("candidates").GetArrayLength());
    }

    [Fact]
    public async Task The_release_year_tells_equal_titles_apart()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        // The last second of 1993 and the first of 2016, in UTC.
        Igdb.Games = $$$"""
            [{"id":{{{_catalogId}}},"name":"Doom","first_release_date":757382399},{"id":{{{_catalogId + 1}}},"name":"Doom","first_release_date":1451606400},
             {"id":{{{_catalogId + 2}}},"name":"Doom"}]
            """;
        Igdb.ExternalGames = $$$"""
            [{"uid":"504230","game":{"id":{{{_catalogId + 3}}},"name":"Celeste","first_release_date":1516838400}},
             {"uid":"504231","game":{{{GameJson(_catalogId + 4, "Unreleased")}}}}]
            """;

        var answer = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Match, new
        {
            games = new object[] { new { title = "Doom" }, new { title = "Celeste", steamAppId = 504230 }, new { title = "Unreleased", steamAppId = 504231 } },
        }));

        var candidates = answer[0].GetProperty("candidates").EnumerateArray()
            .ToDictionary(candidate => candidate.GetProperty("catalogId").GetInt32(), candidate => candidate.GetProperty("releaseYear"));
        Assert.Equal(1993, candidates[_catalogId].GetInt32());
        Assert.Equal(2016, candidates[_catalogId + 1].GetInt32());
        Assert.Equal(JsonValueKind.Null, candidates[_catalogId + 2].ValueKind);
        Assert.Equal(2018, answer[1].GetProperty("match").GetProperty("releaseYear").GetInt32());
        Assert.Equal(JsonValueKind.Null, answer[2].GetProperty("match").GetProperty("releaseYear").ValueKind);
    }

    [Fact]
    public async Task Another_game_with_the_same_name_is_asked_about_and_joins_with_its_year()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        var (old, recent) = (_catalogId, _catalogId + 1);
        Igdb.Games = $$"""[{"id":{{old}},"name":"Prey","first_release_date":1152576000}]""";
        var first = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Import, new { games = new[] { new { title = "Prey", catalogId = old } } }));
        Igdb.Games = $$"""[{"id":{{recent}},"name":"Prey","first_release_date":1493942400}]""";

        var match = (await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Match, new { games = new[] { new { title = "PREY" } } })))[0];

        Assert.Equal(JsonValueKind.Null, match.GetProperty("gameId").ValueKind);
        Assert.Equal(JsonValueKind.Null, match.GetProperty("match").ValueKind);
        Assert.Equal(recent, Assert.Single(match.GetProperty("candidates").EnumerateArray()).GetProperty("catalogId").GetInt32());

        var body = new { games = new[] { new { title = "PREY", catalogId = recent, minutes = 90 } } };
        var second = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Import, body));
        var again = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Import, body));

        Assert.True(second[0].GetProperty("isNew").GetBoolean());
        Assert.NotEqual(first[0].GetProperty("gameId").GetInt32(), second[0].GetProperty("gameId").GetInt32());
        Assert.False(again[0].GetProperty("isNew").GetBoolean());
        Assert.Equal(second[0].GetProperty("gameId").GetInt32(), again[0].GetProperty("gameId").GetInt32());
        await using var context = CreateContext();
        var entries = await context.LibraryEntries.Include(entry => entry.PlayTimes).Where(entry => entry.UserId == owner.Id)
            .OrderBy(entry => entry.Id).ToListAsync(TestContext.Current.CancellationToken);
        Assert.Equal(["Prey", "Prey (2017)"], entries.Select(entry => entry.Title));
        Assert.Empty(entries[0].PlayTimes);
        Assert.Equal(90, Assert.Single(entries[1].PlayTimes).Minutes);
    }

    [Fact]
    public async Task A_name_of_several_games_is_asked_about_even_when_one_of_them_is_there()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        Igdb.Games = $"[{GameJson(_catalogId, "Prey")}]";
        await AsDeviceAsync(key, HttpMethod.Post, Import, new { games = new[] { new { title = "Prey", catalogId = _catalogId } } });
        Igdb.Games = $"[{GameJson(_catalogId, "Prey")},{GameJson(_catalogId + 1, "Prey")}]";

        var match = (await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Match, new { games = new[] { new { title = "Prey" } } })))[0];

        Assert.Equal(JsonValueKind.Null, match.GetProperty("gameId").ValueKind);
        Assert.Equal(2, match.GetProperty("candidates").GetArrayLength());
    }

    [Fact]
    public async Task Equal_names_without_a_year_never_break_the_import()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        var name = new string('n', 200);
        Igdb.Games = "[" + string.Join(',', Enumerable.Range(0, 3).Select(index => GameJson(_catalogId + index, name))) + "]";

        var answer = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Import, new
        {
            games = Enumerable.Range(0, 3).Select(index => new { title = name, catalogId = _catalogId + index }),
        }));

        Assert.All(answer.EnumerateArray(), item => Assert.True(item.GetProperty("isNew").GetBoolean()));
        Assert.Equal(3, await CountGamesAsync(owner));
    }

    [Fact]
    public async Task The_name_alone_is_the_game_that_is_already_there()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        Igdb.Games = $"[{GameJson(_catalogId, "Prey")}]";
        await AsDeviceAsync(key, HttpMethod.Post, Import, new { games = new[] { new { title = "Prey", catalogId = _catalogId } } });

        var answer = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Import, new { games = new[] { new { title = "prey" } } }));

        Assert.False(answer[0].GetProperty("isNew").GetBoolean());
        Assert.Equal(1, await CountGamesAsync(owner));
    }

    [Theory]
    [InlineData("""{}""")]
    [InlineData("""{"games":null}""")]
    [InlineData("""{"games":[null]}""")]
    [InlineData("""{"games":[{}]}""")]
    [InlineData("""{"games":[{"title":" "}]}""")]
    [InlineData("""{"games":[{"title":"a\u0000b"}]}""")]
    [InlineData("""{"games":[{"title":"a\nb"}]}""")]
    [InlineData("""{"games":[{"title":"A","steamAppId":0}]}""")]
    public async Task Invalid_lists_are_refused(string body)
    {
        var (owner, _) = await SeedUsersAsync();
        foreach (var path in new[] { Match, Import })
        {
            using var request = CreateAuthorizedRequest(HttpMethod.Post, path, owner);
            request.Content = new StringContent(body, Encoding.UTF8, "application/json");

            Assert.Equal(HttpStatusCode.BadRequest, (await Client.SendAsync(request, Token)).StatusCode);
        }

        Assert.Equal(0, await CountGamesAsync(owner));
    }

    [Fact]
    public async Task Lists_have_a_largest_size()
    {
        var (owner, _) = await SeedUsersAsync();
        object Games(int count) => new { games = Enumerable.Range(0, count).Select(index => new { title = $"Game {index}" }) };
        Igdb.Games = "[]";

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(owner, HttpMethod.Post, Match, Games(21))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(owner, HttpMethod.Post, Import, Games(51))).StatusCode);
        Assert.Equal(50, (await ReadAsync(await SendAsync(owner, HttpMethod.Post, Import, Games(50)))).GetArrayLength());
    }

    [Fact]
    public async Task Import_adds_each_game_once_with_its_details()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        Igdb.Games = $"[{GameJson(_catalogId, "Celeste")}]";
        Igdb.ExternalGames = "[]";
        var body = new
        {
            games = new object[]
            {
                new { title = "celeste folder", catalogId = _catalogId, minutes = 120 },
                new { title = "Celeste" },
                new { title = "Unknown thing", steamAppId = 999 },
                new { title = "UNKNOWN: thing" },
            },
        };

        var answer = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Import, body));
        var again = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Import, body));

        var ids = answer.EnumerateArray().Select(item => item.GetProperty("gameId").GetInt32()).ToArray();
        Assert.Equal([true, false, true, false], answer.EnumerateArray().Select(item => item.GetProperty("isNew").GetBoolean()));
        Assert.Equal((ids[0], ids[2]), (ids[1], ids[3]));
        Assert.Equal(ids, again.EnumerateArray().Select(item => item.GetProperty("gameId").GetInt32()));
        Assert.All(again.EnumerateArray(), item => Assert.False(item.GetProperty("isNew").GetBoolean()));
        Assert.Equal(2, await CountGamesAsync(owner));
        var celeste = await GameAsync(owner, ids[0]);
        Assert.Equal(("Celeste", "About it", "playing", _catalogId), (
            celeste.GetProperty("title").GetString(), celeste.GetProperty("description").GetString(),
            celeste.GetProperty("status").GetString(), celeste.GetProperty("catalogId").GetInt32()));
        var playTime = celeste.GetProperty("playTime");
        Assert.Equal((120, "pc"), (playTime.GetProperty("minutes").GetInt32(), playTime.GetProperty("selectedSource").GetString()));
        var unknown = await GameAsync(owner, ids[2]);
        Assert.Equal("Unknown thing", unknown.GetProperty("title").GetString());
        Assert.Empty(unknown.GetProperty("playTime").GetProperty("sources").EnumerateArray());
        Assert.Equal(999, await CountAsync($"""SELECT "SteamAppId" AS "Value" FROM "LibraryEntries" WHERE "Id" = {ids[2]}"""));
    }

    [Fact]
    public async Task Import_does_not_change_hours_that_already_count()
    {
        var (owner, other) = await SeedUsersAsync();
        var typed = await CreateGameAsync(owner, "Hades");
        var empty = await CreateGameAsync(owner, "Tunic");
        var foreign = await CreateGameAsync(other, "Hades");
        await SendAsync(owner, HttpMethod.Put, $"/api/library/{typed}/hours", new { minutes = 60 });
        var body = new { games = new[] { new { title = "hades", minutes = 500 }, new { title = "Tunic", minutes = 30 } } };

        var answer = await ReadAsync(await SendAsync(owner, HttpMethod.Post, Import, body));
        await SendAsync(owner, HttpMethod.Post, Import, new { games = new[] { new { title = "Tunic", minutes = 900 } } });

        Assert.Equal([typed, empty], answer.EnumerateArray().Select(item => item.GetProperty("gameId").GetInt32()));
        Assert.Equal(60, (await GameAsync(owner, typed)).GetProperty("playTime").GetProperty("minutes").GetInt32());
        Assert.Equal(30, (await GameAsync(owner, empty)).GetProperty("playTime").GetProperty("minutes").GetInt32());
        Assert.Empty((await GameAsync(other, foreign)).GetProperty("playTime").GetProperty("sources").EnumerateArray());
    }

    [Fact]
    public async Task A_game_is_found_by_steam_number_and_by_catalogue_number()
    {
        var (owner, _) = await SeedUsersAsync();
        Igdb.Games = $"[{GameJson(_catalogId, "Celeste")}]";
        Igdb.ExternalGames = "[]";
        var first = await ReadAsync(await SendAsync(owner, HttpMethod.Post, Import,
            new { games = new object[] { new { title = "A", steamAppId = 77 }, new { title = "B", catalogId = _catalogId } } }));

        var second = await ReadAsync(await SendAsync(owner, HttpMethod.Post, Import,
            new { games = new object[] { new { title = "Renamed", steamAppId = 77 }, new { title = "Other name", catalogId = _catalogId } } }));

        Assert.Equal(
            first.EnumerateArray().Select(item => item.GetProperty("gameId").GetInt32()),
            second.EnumerateArray().Select(item => item.GetProperty("gameId").GetInt32()));
        Assert.Equal(2, await CountGamesAsync(owner));
    }

    [Fact]
    public async Task Two_imports_at_once_add_one_game()
    {
        var (owner, _) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        var body = new { games = new[] { new { title = "Tunic", minutes = 30 } } };

        var responses = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => AsDeviceAsync(key, HttpMethod.Post, Import, body)));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(1, await CountGamesAsync(owner));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task With_steam_linked_its_achievements_wait_to_be_read(bool linked)
    {
        var (owner, _) = await SeedUsersAsync();
        if (linked)
        {
            await LinkSteamAsync(owner);
        }

        Igdb.ExternalGames = "[]";
        var answer = await ReadAsync(await SendAsync(owner, HttpMethod.Post, Import, new { games = new[] { new { title = "Celeste", steamAppId = 504230 } } }));

        var game = answer[0].GetProperty("gameId").GetInt32();
        // The worker may have read them already, which leaves the date of the next reading.
        Assert.Equal(linked ? 1 : 0, await CountAsync(
            $"""SELECT count(*)::int AS "Value" FROM "LibraryEntries" WHERE "Id" = {game} AND "SteamAchievementsDueAt" IS NOT NULL"""));
    }

    [Fact]
    public async Task Official_steam_achievements_are_only_of_who_linked_steam()
    {
        var (owner, _) = await SeedUsersAsync();
        var appId = _catalogId + 7;
        await using (var context = CreateContext())
        {
            context.GameAchievements.Add(new GameAchievement
            {
                GameKey = $"steam:{appId}", Metric = "steam", Tier = 1, Target = 1, Difficulty = AchievementDifficulty.Easy,
            });
            await context.SaveChangesAsync(Token);
        }

        Igdb.ExternalGames = "[]";
        var imported = await ReadAsync(await SendAsync(owner, HttpMethod.Post, Import, new { games = new[] { new { title = "Celeste", steamAppId = appId } } }));
        var game = imported[0].GetProperty("gameId").GetInt32();
        async Task<(int Listed, int OnCard)> CountAsync()
        {
            var list = await ReadAsync(await SendAsync(owner, HttpMethod.Get, $"/api/library/{game}/achievements"));
            var card = await GameAsync(owner, game);
            return (list.GetProperty("items").EnumerateArray().Count(item => item.GetProperty("metric").GetString() == "steam"),
                card.GetProperty("progress").GetProperty("total").GetInt32() - list.GetProperty("total").GetInt32());
        }

        Assert.Equal((0, 0), await CountAsync());

        await LinkSteamAsync(owner);
        Assert.Equal((1, 0), await CountAsync());
        Assert.Equal(appId, await this.CountAsync($"""SELECT "SteamAppId" AS "Value" FROM "LibraryEntries" WHERE "Id" = {game}"""));
    }

    [Fact]
    public async Task A_failing_catalogue_imports_nothing()
    {
        var (owner, _) = await SeedUsersAsync();
        Igdb.Games = "[]";
        foreach (var (path, body) in new (string, object)[]
        {
            (Match, new { games = new[] { new { title = "Celeste" } } }),
            (Import, new { games = new object[] { new { title = "Other" }, new { title = "Celeste", catalogId = _catalogId } } }),
        })
        {
            Igdb.NextGamesResponse = () => StubIgdbHandler.Json("{}", HttpStatusCode.InternalServerError);

            await AssertProblemAsync(await SendAsync(owner, HttpMethod.Post, path, body), HttpStatusCode.ServiceUnavailable, "catalog_unavailable");
        }

        await AssertProblemAsync(
            await SendAsync(owner, HttpMethod.Post, Import, new { games = new[] { new { title = "Nobody", catalogId = _catalogId + 5 } } }),
            HttpStatusCode.BadRequest, "catalog_game_not_found");
        Assert.Equal(0, await CountGamesAsync(owner));
    }

    private async Task<int> CountGamesAsync(User user) =>
        await CountAsync($"""SELECT count(*)::int AS "Value" FROM "LibraryEntries" WHERE "UserId" = {user.Id}""");

    private async Task<int> CountAsync(FormattableString query)
    {
        await using var context = CreateContext();
        return await context.Database.SqlQuery<int>(query).SingleAsync(Token);
    }
}

/// <summary>A site without a catalogue works with titles only.</summary>
public sealed class InstalledGamesWithoutCatalogTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    protected override bool HasCatalog => false;

    [Fact]
    public async Task Titles_are_enough()
    {
        var (owner, _) = await SeedUsersAsync();
        var games = new { games = new object[] { new { title = "Celeste", steamAppId = 504230, catalogId = 1 } } };

        var match = await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/library/installed/match", games));
        var imported = await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/library/installed/import", games));

        Assert.Equal(JsonValueKind.Null, match[0].GetProperty("match").ValueKind);
        Assert.Empty(match[0].GetProperty("candidates").EnumerateArray());
        var game = await GameAsync(owner, imported[0].GetProperty("gameId").GetInt32());
        Assert.Equal(("Celeste", JsonValueKind.Null), (game.GetProperty("title").GetString(), game.GetProperty("catalogId").ValueKind));
        Assert.Empty(Igdb.Requests);
    }
}
