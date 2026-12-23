#nullable enable

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Devices;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameSphere_backend.Tests.InstalledGames;

/// <summary>Criteria 91 and 92, derived from the plan: repeats inside one request and at once, and bad input.</summary>
public sealed class InstalledGamesIndependentTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const string Import = "/api/library/installed/import";

    protected override bool HasCatalog => false;

    [Fact]
    public async Task Repeats_inside_one_request_add_one_game()
    {
        var (owner, key) = await ArrangeAsync();
        var games = new object[]
        {
            new { title = "Celeste™", minutes = 100 },
            new { title = "celeste", minutes = 200 },
            new { title = "  CELESTE®  " },
            new { title = "Hades", steamAppId = 1145360 },
            new { title = "Hades from the folder", steamAppId = 1145360 },
        };

        var first = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Import, new { games }));
        var again = await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Import, new { games }));

        Assert.Equal(2, await CountAsync(owner));
        Assert.Equal(first.EnumerateArray().Select(Id), again.EnumerateArray().Select(Id));
        Assert.All(again.EnumerateArray(), item => Assert.False(item.GetProperty("isNew").GetBoolean()));
        Assert.Equal(100, (await GameAsync(owner, Id(first[0]))).GetProperty("playTime").GetProperty("minutes").GetInt32());
    }

    [Fact]
    public async Task The_same_large_import_at_once_adds_each_game_once()
    {
        var (owner, key) = await ArrangeAsync();
        var games = Enumerable.Range(0, 50).Select(index => new { title = $"Game {index}", minutes = 700 }).ToArray();

        var answers = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => AsDeviceAsync(key, HttpMethod.Post, Import, new { games })));

        Assert.All(answers, answer => Assert.Equal(HttpStatusCode.OK, answer.StatusCode));
        Assert.Equal(50, await CountAsync(owner));
        await using var context = CreateContext();
        var perGame = await context.EarnedAchievements.Where(earned => earned.LibraryEntry!.UserId == owner.Id)
            .GroupBy(earned => earned.LibraryEntryId).Select(group => group.Count()).ToListAsync(Token);
        Assert.Equal(50, perGame.Count);
        Assert.Single(perGame.Distinct());
    }

    [Theory]
    [InlineData("""{"games":[{"title":"A\u0000B"}]}""")]
    [InlineData("""{"games":[{"title":"A\nB"}]}""")]
    [InlineData("""{"games":[{"title":"   "}]}""")]
    [InlineData("""{"games":[{}]}""")]
    [InlineData("""{"games":[null]}""")]
    [InlineData("""{"games":null}""")]
    [InlineData("""{}""")]
    [InlineData("""{"games":[{"title":"A","minutes":-1}]}""")]
    [InlineData("""{"games":[{"title":"A","minutes":6000001}]}""")]
    [InlineData("""{"games":[{"title":"A","steamAppId":0}]}""")]
    [InlineData("""{"games":[{"title":"A","catalogId":-3}]}""")]
    [InlineData("""{"games":[{"title":"Good"},{"title":"A\u0000B"}]}""")]
    public async Task Bad_input_is_refused_whole(string body)
    {
        var (owner, key) = await ArrangeAsync();

        foreach (var path in new[] { Import, "/api/library/installed/match" })
        {
            // The match has no minutes and no catalogue number.
            if (path != Import && (body.Contains("minutes") || body.Contains("catalogId")))
            {
                continue;
            }

            var answer = await AsDeviceAsync(key, HttpMethod.Post, path, new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
            Assert.Equal(HttpStatusCode.BadRequest, answer.StatusCode);
        }

        Assert.Equal(0, await CountAsync(owner));
    }

    [Fact]
    public async Task The_longest_title_is_accepted_and_one_more_is_not()
    {
        var (owner, key) = await ArrangeAsync();

        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Import, new { games = new[] { new { title = new string('a', 200) } } }));
        var longer = await AsDeviceAsync(key, HttpMethod.Post, Import, new { games = new[] { new { title = new string('a', 201) } } });

        Assert.Equal(HttpStatusCode.BadRequest, longer.StatusCode);
        Assert.Equal(1, await CountAsync(owner));
    }

    [Fact]
    public async Task Titles_of_symbols_and_of_other_alphabets_stay_different_games()
    {
        var (owner, key) = await ArrangeAsync();
        var games = new[] { "龍が如く", "大神", "!!!", "???", "™" }.Select(title => new { title }).ToArray();

        await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, Import, new { games }));

        Assert.Equal(5, await CountAsync(owner));
    }

    private async Task<(User Owner, string Key)> ArrangeAsync()
    {
        var (owner, _) = await SeedUsersAsync();
        return (owner, await PairAsync(owner));
    }

    private static int Id(JsonElement item) => item.GetProperty("gameId").GetInt32();

    private async Task<int> CountAsync(User user)
    {
        await using var context = CreateContext();
        return await context.LibraryEntries.CountAsync(entry => entry.UserId == user.Id, Token);
    }
}
