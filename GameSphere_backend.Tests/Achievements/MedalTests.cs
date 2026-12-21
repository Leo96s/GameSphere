#nullable enable

using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Xunit;

namespace GameSphere_backend.Tests.Achievements;

public sealed class MedalTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    public MedalTests(PostgreSqlFixture database) : base(database)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Without_games_every_medal_is_still_to_earn()
    {
        var (user, _) = await SeedUsersAsync();

        var medals = await MedalsAsync(user);

        Assert.Equal(11, medals.Count);
        Assert.All(medals.Values, medal =>
        {
            Assert.Equal((0L, 0), State(medal));
            Assert.Equal(3, medal.GetProperty("goals").GetArrayLength());
        });
    }

    [Fact]
    public async Task Games_genres_and_hours_count_only_for_their_owner()
    {
        var (owner, other) = await SeedUsersAsync();
        var games = new List<int>();
        for (var number = 1; number <= 5; number++)
        {
            games.Add(await CreateGameAsync(owner, $"Game {number}", number <= 3 ? ["action", "rpg"] : ["rpg"]));
        }

        // 49 h 59 min is not 50 hours yet.
        await SetMinutesAsync(owner, games[0], 40 * 60);
        await SetMinutesAsync(owner, games[1], 9 * 60 + 59);
        var before = await MedalsAsync(owner);
        await SetMinutesAsync(owner, games[1], 10 * 60);
        var after = await MedalsAsync(owner);

        Assert.Equal((5L, 1), State(before["games"]));
        Assert.Equal((3L, 1), State(before["action"]));
        Assert.Equal((5L, 1), State(before["rpg"]));
        Assert.Equal((0L, 0), State(before["puzzle"]));
        Assert.Equal((49L, 0), State(before["hours"]));
        Assert.Equal((50L, 1), State(after["hours"]));
        Assert.All((await MedalsAsync(other)).Values, medal => Assert.Equal((0L, 0), State(medal)));
    }

    [Fact]
    public async Task Achievements_count_once_and_give_no_extra_xp()
    {
        var (user, _) = await SeedUsersAsync();
        await UploadAsync(user, await CreateGameAsync(user, "Minecraft"));
        var progress = await ReadAsync(user, "/api/library/progress");
        var once = await MedalsAsync(user);

        await UploadAsync(user, await CreateGameAsync(user, "My other world"));
        var twice = await MedalsAsync(user);

        Assert.Equal(progress.GetProperty("completed").GetInt64(), State(once["achievements"]).Value);
        Assert.InRange(State(once["hard"]).Value, 1, State(once["achievements"]).Value - 1);
        Assert.Equal(State(once["achievements"]), State(twice["achievements"]));
        Assert.Equal(State(once["hard"]), State(twice["hard"]));
        Assert.Equal(progress.GetRawText(), (await ReadAsync(user, "/api/library/progress")).GetRawText());
    }

    [Fact]
    public async Task Medals_alone_give_no_xp()
    {
        var (user, _) = await SeedUsersAsync();
        for (var number = 1; number <= 5; number++)
        {
            // Never played, so there is no achievement of hours or of games, only the medal.
            await CreateGameAsync(user, $"Game {number}");
        }

        Assert.Equal((5L, 1), State((await MedalsAsync(user))["games"]));
        Assert.Equal(0, (await ReadAsync(user, "/api/library/progress")).GetProperty("xp").GetInt64());
    }

    private static (long Value, int Tier) State(JsonElement medal) => (medal.GetProperty("value").GetInt64(), medal.GetProperty("tier").GetInt32());

    private async Task<Dictionary<string, JsonElement>> MedalsAsync(User user) =>
        (await ReadAsync(user, "/api/library/medals")).EnumerateArray().ToDictionary(medal => medal.GetProperty("id").GetString()!);

    private async Task<JsonElement> ReadAsync(User user, string uri) =>
        await SendAsync(CreateAuthorizedRequest(HttpMethod.Get, uri, user), HttpStatusCode.OK);

    private async Task<int> CreateGameAsync(User user, string title, params string[] genres)
    {
        var request = CreateAuthorizedRequest(HttpMethod.Post, "/api/library", user);
        request.Content = JsonContent.Create(new { title, genres });
        return (await SendAsync(request, HttpStatusCode.Created)).GetProperty("id").GetInt32();
    }

    private async Task SetMinutesAsync(User user, int game, int minutes)
    {
        var request = CreateAuthorizedRequest(HttpMethod.Put, $"/api/library/{game}/hours", user);
        request.Content = JsonContent.Create(new { minutes });
        await SendAsync(request, HttpStatusCode.OK);
    }

    private async Task UploadAsync(User user, int game)
    {
        var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        var save = """{"stats":{"minecraft:custom":{"minecraft:jump":90000}},"DataVersion":3955}""";
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(save)), "file", "game.sav" } };
        await SendAsync(request, HttpStatusCode.Created);
    }

    private async Task<JsonElement> SendAsync(HttpRequestMessage request, HttpStatusCode expected)
    {
        using (request)
        {
            using var response = await Client.SendAsync(request, Token);
            Assert.Equal(expected, response.StatusCode);
            return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        }
    }
}
