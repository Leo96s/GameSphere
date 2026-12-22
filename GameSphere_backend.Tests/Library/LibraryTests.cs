#nullable enable

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Services;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameSphere_backend.Tests.Library;

public sealed class LibraryTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    public LibraryTests(PostgreSqlFixture database) : base(database)
    {
    }

    [Fact]
    public async Task Anonymous_requests_are_rejected()
    {
        var response = await Client.GetAsync("/api/library", Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Created_game_belongs_to_the_authenticated_user()
    {
        var (owner, other) = await SeedUsersAsync();

        var response = await SendAsync(HttpMethod.Post, "/api/library", owner, new
        {
            id = 999999,
            userId = other.Id,
            title = "  Dave the Diver ",
            description = "Sushi and fish.",
            genres = new[] { "adventure", "simulation" },
            releaseDate = "2023-06-28",
            cardColor = "sea",
            status = "playing",
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var game = await ReadAsync(response);
        var id = game.GetProperty("id").GetInt32();
        Assert.EndsWith($"/api/library/{id}", response.Headers.Location!.ToString(), StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(999999, id);
        Assert.Equal("Dave the Diver", game.GetProperty("title").GetString());
        Assert.Equal("2023-06-28", game.GetProperty("releaseDate").GetString());
        Assert.Equal("sea", game.GetProperty("cardColor").GetString());
        Assert.Equal("playing", game.GetProperty("status").GetString());
        Assert.False(game.TryGetProperty("userId", out _));

        await using var context = CreateContext();
        Assert.Equal(owner.Id, (await context.LibraryEntries.SingleAsync(entry => entry.Id == id, Token)).UserId);
    }

    [Theory]
    [InlineData("""{"title":"   "}""")]
    [InlineData("""{"genres":["action"]}""")]
    [InlineData("""{"title":"Game","genres":["not-a-genre"]}""")]
    [InlineData("""{"title":"Game","genres":["action","action"]}""")]
    [InlineData("""{"title":"Game","genres":null}""")]
    [InlineData("""{"title":"Game","genres":[null]}""")]
    [InlineData("""{"title":"Game","cardColor":"#ff0000"}""")]
    [InlineData("""{"title":"Game","status":99}""")]
    [InlineData("""{"title":"Game\u0000"}""")]
    [InlineData("""{"title":"Game","description":"a\u0000b"}""")]
    public async Task Invalid_game_is_rejected(string body)
    {
        var (owner, _) = await SeedUsersAsync();
        using var request = CreateAuthorizedRequest(HttpMethod.Post, "/api/library", owner);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        var response = await Client.SendAsync(request, Token);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await using var context = CreateContext();
        Assert.False(await context.LibraryEntries.AnyAsync(entry => entry.UserId == owner.Id, Token));
    }

    [Fact]
    public async Task Title_longer_than_200_characters_is_rejected()
    {
        var (owner, _) = await SeedUsersAsync();

        Assert.Equal(HttpStatusCode.Created, (await SendAsync(HttpMethod.Post, "/api/library", owner, new { title = new string('a', 200) })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Post, "/api/library", owner, new { title = new string('b', 201) })).StatusCode);
    }

    [Fact]
    public async Task Same_title_twice_is_a_conflict_only_for_the_same_user()
    {
        var (owner, other) = await SeedUsersAsync();
        await CreateGameAsync(owner, "Celeste");

        var duplicate = await SendAsync(HttpMethod.Post, "/api/library", owner, new { title = "Celeste" });

        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
        Assert.Equal("application/problem+json", duplicate.Content.Headers.ContentType!.MediaType);
        Assert.Equal("title_taken", (await ReadAsync(duplicate)).GetProperty("code").GetString());
        await CreateGameAsync(other, "Celeste");
    }

    [Fact]
    public async Task Another_users_game_looks_like_it_does_not_exist()
    {
        var (owner, other) = await SeedUsersAsync();
        var id = await CreateGameAsync(owner, "Minecraft");

        var responses = new[]
        {
            await SendAsync(HttpMethod.Get, $"/api/library/{id}", other),
            await SendAsync(HttpMethod.Put, $"/api/library/{id}/status", other, new { status = "archived" }),
            await SendAsync(HttpMethod.Put, $"/api/library/{id}/hours", other, new { minutes = 60 }),
            await ImportHoursAsync(id, other, "hours.csv", "game,hours\nMinecraft,3"),
        };

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
        Assert.Equal(0, (await ReadAsync(await SendAsync(HttpMethod.Get, "/api/library", other))).GetProperty("total").GetInt32());
        await using var context = CreateContext();
        var entry = await context.LibraryEntries.Include(candidate => candidate.PlayTimes).SingleAsync(candidate => candidate.Id == id, Token);
        Assert.Equal("Minecraft", entry.Title);
        Assert.Empty(entry.PlayTimes);
    }

    [Fact]
    public async Task Owner_can_change_the_status_and_the_colour_and_nothing_else_moves()
    {
        var (owner, _) = await SeedUsersAsync();
        var id = await CreateGameAsync(owner, "Portal", genre: "puzzle");

        await SendAsync(HttpMethod.Put, $"/api/library/{id}/status", owner, new { status = "finished", title = "Portal 2" });
        var response = await SendAsync(HttpMethod.Put, $"/api/library/{id}/color", owner, new { color = "slate", genres = new[] { "rpg" } });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var game = await ReadAsync(await SendAsync(HttpMethod.Get, $"/api/library/{id}", owner));
        Assert.Equal("Portal", game.GetProperty("title").GetString());
        Assert.Equal("finished", game.GetProperty("status").GetString());
        Assert.Equal("slate", game.GetProperty("cardColor").GetString());
        Assert.Equal("puzzle", Assert.Single(game.GetProperty("genres").EnumerateArray()).GetString());
    }

    [Fact]
    public async Task List_filters_sorts_and_pages()
    {
        var (owner, _) = await SeedUsersAsync();
        await CreateGameAsync(owner, "Zelda 100%", "finished", "adventure");
        var hades = await CreateGameAsync(owner, "Hades", "playing", "action");
        var celeste = await CreateGameAsync(owner, "Celeste", "playing", "action");
        await SendAsync(HttpMethod.Put, $"/api/library/{celeste}/hours", owner, new { minutes = 90 });
        await SendAsync(HttpMethod.Put, $"/api/library/{hades}/hours", owner, new { minutes = 600 });

        Assert.Equal(["Celeste", "Hades", "Zelda 100%"], await TitlesAsync(owner, "sort=title"));
        Assert.Equal(["Hades", "Celeste", "Zelda 100%"], await TitlesAsync(owner, "sort=hours"));
        Assert.Equal(["Celeste", "Hades"], await TitlesAsync(owner, "sort=title&status=playing&genre=action"));
        Assert.Equal(["Hades"], await TitlesAsync(owner, "search=hADe"));
        Assert.Equal(["Zelda 100%"], await TitlesAsync(owner, "search=%25"));
        Assert.Equal(["Hades"], await TitlesAsync(owner, "sort=title&page=2&pageSize=1"));

        var page = await ReadAsync(await SendAsync(HttpMethod.Get, "/api/library?pageSize=1", owner));
        Assert.Equal(3, page.GetProperty("total").GetInt32());
    }

    [Theory]
    [InlineData("pageSize=101")]
    [InlineData("pageSize=0")]
    [InlineData("page=0")]
    [InlineData("page=2147483647&pageSize=100")]
    [InlineData("status=99")]
    [InlineData("sort=password")]
    [InlineData("genre=not-a-genre")]
    public async Task Invalid_list_query_is_rejected(string query)
    {
        var (owner, _) = await SeedUsersAsync();

        var response = await SendAsync(HttpMethod.Get, $"/api/library?{query}", owner);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Typed_hours_replace_the_previous_value()
    {
        var (owner, _) = await SeedUsersAsync();
        var id = await CreateGameAsync(owner, "Hades");

        await SendAsync(HttpMethod.Put, $"/api/library/{id}/hours", owner, new { minutes = 60 });
        var response = await SendAsync(HttpMethod.Put, $"/api/library/{id}/hours", owner, new { minutes = 95 });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var playTime = (await ReadAsync(response)).GetProperty("playTime");
        Assert.Equal(95, playTime.GetProperty("minutes").GetInt32());
        Assert.Equal("manual", playTime.GetProperty("selectedSource").GetString());
        Assert.Single(playTime.GetProperty("sources").EnumerateArray());
    }

    [Theory]
    [InlineData("""{"minutes":-1}""")]
    [InlineData("""{"minutes":6000001}""")]
    [InlineData("""{}""")]
    public async Task Invalid_typed_hours_are_rejected(string body)
    {
        var (owner, _) = await SeedUsersAsync();
        var id = await CreateGameAsync(owner, "Hades");
        using var request = CreateAuthorizedRequest(HttpMethod.Put, $"/api/library/{id}/hours", owner);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        Assert.Equal(HttpStatusCode.BadRequest, (await Client.SendAsync(request, Token)).StatusCode);
    }

    [Fact]
    public async Task Imported_hours_are_kept_apart_from_typed_hours_and_never_added()
    {
        var (owner, _) = await SeedUsersAsync();
        var id = await CreateGameAsync(owner, "Dave the Diver");
        await SendAsync(HttpMethod.Put, $"/api/library/{id}/hours", owner, new { minutes = 60 });

        var response = await ImportHoursAsync(id, owner, "hours.csv", "jogo,horas\nMinecraft,118\ndave the diver,47.8");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var playTime = (await ReadAsync(response)).GetProperty("playTime");
        Assert.Equal(2868, playTime.GetProperty("minutes").GetInt32());
        Assert.Equal("file", playTime.GetProperty("selectedSource").GetString());
        Assert.Equal(2, playTime.GetProperty("sources").GetArrayLength());
    }

    [Theory]
    [InlineData("hours.csv", "game,hours\nOther game,3\nAnother,4", "hours_game_not_found")]
    [InlineData("hours.csv", "not a table", "hours_file_invalid")]
    [InlineData("hours.json", "{", "hours_file_invalid")]
    [InlineData("hours.exe", "game,hours\nHades,3", "hours_file_type")]
    public async Task Unusable_hours_file_is_rejected_with_a_reason(string name, string content, string code)
    {
        var (owner, _) = await SeedUsersAsync();
        var id = await CreateGameAsync(owner, "Hades");

        var response = await ImportHoursAsync(id, owner, name, content);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await ReadAsync(response)).GetProperty("code").GetString());
    }

    [Fact]
    public async Task Hours_file_over_the_limit_is_rejected()
    {
        var (owner, _) = await SeedUsersAsync();
        var id = await CreateGameAsync(owner, "Hades");

        var response = await ImportHoursAsync(id, owner, "hours.csv", "game,hours\nHades,3\n" + new string('\n', 256 * 1024));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Library_is_deleted_only_after_the_recovery_window()
    {
        var (expired, recoverable) = await SeedUsersAsync();
        var expiredGame = await CreateGameAsync(expired, "Hades");
        await SendAsync(HttpMethod.Put, $"/api/library/{expiredGame}/hours", expired, new { minutes = 60 });
        await CreateGameAsync(recoverable, "Hades");
        var now = DateTime.UtcNow;
        await using var context = CreateContext();
        await context.Users.Where(user => user.Id == expired.Id).ExecuteUpdateAsync(set => set
            .SetProperty(user => user.isActive, false).SetProperty(user => user.DeactivatedAt, now.AddDays(-31)), Token);
        await context.Users.Where(user => user.Id == recoverable.Id).ExecuteUpdateAsync(set => set
            .SetProperty(user => user.isActive, false).SetProperty(user => user.DeactivatedAt, now.AddDays(-29)), Token);

        await new AccountAnonymizer(context, new InMemorySaveStorage()).AnonymizeExpiredAccountsAsync(now, Token);

        Assert.False(await context.LibraryEntries.AnyAsync(entry => entry.UserId == expired.Id, Token));
        Assert.False(await context.PlayTimeRecords.AnyAsync(record => record.LibraryEntryId == expiredGame, Token));
        Assert.True(await context.LibraryEntries.AnyAsync(entry => entry.UserId == recoverable.Id, Token));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string uri, User user, object? body = null)
    {
        using var request = CreateAuthorizedRequest(method, uri, user);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await Client.SendAsync(request, Token);
    }

    private async Task<HttpResponseMessage> ImportHoursAsync(int id, User user, string fileName, string content)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{id}/hours/import", user);
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(content)), "file", fileName } };
        return await Client.SendAsync(request, Token);
    }

    private async Task<int> CreateGameAsync(User user, string title, string status = "playing", string genre = "action")
    {
        var response = await SendAsync(HttpMethod.Post, "/api/library", user, new { title, status, genres = new[] { genre } });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadAsync(response)).GetProperty("id").GetInt32();
    }

    private async Task<string[]> TitlesAsync(User user, string query)
    {
        var page = await ReadAsync(await SendAsync(HttpMethod.Get, $"/api/library?{query}", user));
        return page.GetProperty("items").EnumerateArray().Select(item => item.GetProperty("title").GetString()!).ToArray();
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);
}
