#nullable enable

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Infrastructure;
using Xunit;

namespace GameSphere_backend.Tests.Devices;

/// <summary>Criteria 139 to 141: a PC does what the site does in the library, only for its owner.</summary>
public sealed class DeviceSiteFunctionTests(PostgreSqlFixture database) : DeviceTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const int Dave = 1868140;
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private static readonly byte[] Save = Encoding.UTF8.GetBytes("{\"stats\":{}}");

    [Fact]
    public async Task A_pc_changes_a_game_of_its_owner_and_not_of_another_person()
    {
        var (owner, other) = await SeedUsersAsync();
        var theirs = await CreateGameAsync(other, "Theirs");
        var key = await PairAsync(owner);
        var created = await AsDeviceAsync(key, HttpMethod.Post, "/api/library", new { title = "Celeste" });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var mine = (await AnswerAsync(owner, created)).GetProperty("id").GetInt32();

        var changes = new (HttpMethod Method, string Path, Func<object?> Body)[]
        {
            (HttpMethod.Put, "status", () => new { status = "finished" }),
            (HttpMethod.Put, "color", () => new { color = "red" }),
            (HttpMethod.Put, "review", () => new { score = 8, text = "Good." }),
            (HttpMethod.Delete, "review", () => null),
            (HttpMethod.Put, "hours", () => new { minutes = 90 }),
            (HttpMethod.Post, "hours/import", () => Form("game,hours\nCeleste,2", "hours.csv")),
            (HttpMethod.Put, "hours/source", () => new { source = "manual" }),
            (HttpMethod.Put, "cover", () => Form(Jpeg, "cover.jpg")),
        };
        foreach (var (method, path, body) in changes)
        {
            await AnswerAsync(owner, await AsDeviceAsync(key, method, $"/api/library/{mine}/{path}", body()));
            await AssertProblemAsync(await AsDeviceAsync(key, method, $"/api/library/{theirs}/{path}", body()), HttpStatusCode.NotFound, "game_not_found");
        }

        var game = await GameAsync(owner, mine);
        Assert.Equal("finished", game.GetProperty("status").GetString());
        Assert.Equal("red", game.GetProperty("cardColor").GetString());
        Assert.Equal(90, game.GetProperty("playTime").GetProperty("minutes").GetInt32());
        Assert.True(game.GetProperty("hasOwnCover").GetBoolean());
        Assert.Equal("playing", (await GameAsync(other, theirs)).GetProperty("status").GetString());
    }

    [Fact]
    public async Task A_pc_downloads_and_deletes_the_saves_and_games_of_its_owner_only()
    {
        var (owner, other) = await SeedUsersAsync();
        var mine = await CreateGameAsync(owner, "Mine");
        var theirs = await CreateGameAsync(other, "Theirs");
        var key = await PairAsync(owner);
        var save = await UploadAsync(key, mine);
        var foreign = await UploadAsync(await PairAsync(other), theirs);

        var download = await AsDeviceAsync(key, HttpMethod.Get, $"/api/library/{mine}/saves/{save}/content");
        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(Save, await download.Content.ReadAsByteArrayAsync(Token));

        foreach (var (method, path) in new[]
        {
            (HttpMethod.Get, $"/api/library/{theirs}/saves/{foreign}/content"),
            (HttpMethod.Get, $"/api/library/{mine}/saves/{foreign}/content"),
            (HttpMethod.Delete, $"/api/library/{theirs}/saves/{foreign}"),
            (HttpMethod.Delete, $"/api/library/{mine}/saves/{foreign}"),
            (HttpMethod.Delete, $"/api/library/{theirs}"),
        })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await AsDeviceAsync(key, method, path)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NoContent, (await AsDeviceAsync(key, HttpMethod.Delete, $"/api/library/{mine}/saves/{save}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await AsDeviceAsync(key, HttpMethod.Delete, $"/api/library/{mine}")).StatusCode);
        await AssertProblemAsync(await SendAsync(owner, HttpMethod.Get, $"/api/library/{mine}"), HttpStatusCode.NotFound, "game_not_found");
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(other, HttpMethod.Get, $"/api/library/{theirs}/saves/{foreign}/content")).StatusCode);
    }

    [Fact]
    public async Task A_pc_reads_and_imports_from_the_linked_steam()
    {
        var (owner, other) = await SeedUsersAsync();
        var key = await PairAsync(owner);
        var mine = await CreateGameAsync(owner, "Dave");
        var theirs = await CreateGameAsync(other, "Dave the Diver");
        Steam.Games = [(Dave, "DAVE THE DIVER", 120), (504230, "Celeste", 60)];
        await LinkSteamAsync(owner);

        var status = await AnswerAsync(owner, await AsDeviceAsync(key, HttpMethod.Get, "/api/steam"));
        Assert.True(status.GetProperty("isLinked").GetBoolean());
        var games = await AnswerAsync(owner, await AsDeviceAsync(key, HttpMethod.Get, "/api/steam/games"));
        Assert.Equal(2, games.GetArrayLength());
        var imported = await AnswerAsync(owner, await AsDeviceAsync(key, HttpMethod.Post, "/api/steam/import", new { appIds = new[] { 504230 } }));
        Assert.Equal(1, imported.GetProperty("added").GetInt32());
        await AnswerAsync(owner, await AsDeviceAsync(key, HttpMethod.Put, $"/api/steam/games/{Dave}/library/{mine}"));
        Assert.Equal(120, (await GameAsync(owner, mine)).GetProperty("playTime").GetProperty("minutes").GetInt32());

        await AssertProblemAsync(await AsDeviceAsync(key, HttpMethod.Put, $"/api/steam/games/{Dave}/library/{theirs}"), HttpStatusCode.NotFound, "game_not_found");
        // The other person has no Steam, and the PC of that person sees nothing of this one.
        var foreign = await ReadAsync(await AsDeviceAsync(await PairAsync(other), HttpMethod.Get, "/api/steam"));
        Assert.False(foreign.GetProperty("isLinked").GetBoolean());
    }

    [Fact]
    public async Task A_pc_lists_only_the_pcs_of_its_owner()
    {
        var (owner, other) = await SeedUsersAsync();
        var key = await PairAsync(owner, "Desk");
        await PairAsync(owner, "Handheld");
        await PairAsync(other, "Foreign");

        var devices = await AnswerAsync(owner, await AsDeviceAsync(key, HttpMethod.Get, "/api/devices"));

        Assert.Equal(["Desk", "Handheld"], devices.EnumerateArray().Select(device => device.GetProperty("name").GetString()!));
    }

    [Fact]
    public async Task Removals_of_games_and_saves_share_a_limit_per_person()
    {
        var (owner, other) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Mine");
        var key = await PairAsync(owner);
        for (var count = 0; count < 15; count++)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await AsDeviceAsync(key, HttpMethod.Delete, "/api/library/999999")).StatusCode);
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(owner, HttpMethod.Delete, $"/api/library/{game}/saves/999999")).StatusCode);
        }

        foreach (var refused in new[]
        {
            await AsDeviceAsync(key, HttpMethod.Delete, $"/api/library/{game}"),
            await AsDeviceAsync(key, HttpMethod.Delete, $"/api/library/{game}/saves/999999"),
            await SendAsync(owner, HttpMethod.Delete, $"/api/library/{game}"),
        })
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        }

        Assert.Equal(HttpStatusCode.OK, (await SendAsync(owner, HttpMethod.Get, $"/api/library/{game}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await AsDeviceAsync(key, HttpMethod.Get, $"/api/library/{game}/saves/999999/content")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(other, HttpMethod.Delete, "/api/library/999999")).StatusCode);
    }

    [Fact]
    public async Task Save_downloads_have_a_limit_per_person()
    {
        var (owner, other) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Mine");
        var key = await PairAsync(owner);
        var path = $"/api/library/{game}/saves/{await UploadAsync(key, game)}/content";
        for (var count = 0; count < 15; count++)
        {
            Assert.Equal(HttpStatusCode.OK, (await AsDeviceAsync(key, HttpMethod.Get, path)).StatusCode);
            Assert.Equal(HttpStatusCode.OK, (await SendAsync(owner, HttpMethod.Get, path)).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await AsDeviceAsync(key, HttpMethod.Get, path)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await SendAsync(owner, HttpMethod.Get, path)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(other, HttpMethod.Get, path)).StatusCode);
    }

    /// <summary>The answer of a success, which never has the email or the Steam number of the person.</summary>
    private static async Task<JsonElement> AnswerAsync(User owner, HttpResponseMessage response)
    {
        var answer = await ReadAsync(response);
        var text = answer.GetRawText();
        Assert.DoesNotContain(owner.Email!, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(SteamId, text);
        return answer;
    }

    private async Task<int> UploadAsync(string key, int game) =>
        (await ReadAsync(await AsDeviceAsync(key, HttpMethod.Post, $"/api/library/{game}/saves", Form(Save, "stats.json")))).GetProperty("id").GetInt32();

    private static MultipartFormDataContent Form(string text, string name) => Form(Encoding.UTF8.GetBytes(text), name);

    private static MultipartFormDataContent Form(byte[] content, string name)
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        return new MultipartFormDataContent { { file, "file", name } };
    }
}
