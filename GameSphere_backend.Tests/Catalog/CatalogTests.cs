#nullable enable

using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace GameSphere_backend.Tests.Catalog;

public sealed class CatalogTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    private const string Search = "/api/catalog/games?title=";
    private static int _lastGameId = 1000;

    private readonly StubIgdbHandler _igdb = new();
    private readonly int _gameId = Interlocked.Increment(ref _lastGameId);

    public CatalogTests(PostgreSqlFixture database) : base(database)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<CatalogOptions>(options =>
        {
            options.ClientId = "test-client";
            options.ClientSecret = "test-secret";
        });
        services.AddHttpClient(IgdbClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _igdb);
    }

    [Fact]
    public async Task Anonymous_search_is_rejected()
    {
        var response = await Client.GetAsync(Search + "dave", Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(_igdb.Requests);
    }

    [Fact]
    public async Task Search_returns_the_details_that_fill_the_form()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $"[{Game("abc12")}]";

        var game = Assert.Single(await SearchAsync(owner, "Dave the Diver"));

        Assert.Equal(_gameId, game.GetProperty("id").GetInt32());
        Assert.Equal("Dave the Diver", game.GetProperty("title").GetString());
        Assert.Equal("Sushi and fish.", game.GetProperty("description").GetString());
        Assert.Equal("2023-06-28", game.GetProperty("releaseDate").GetString());
        // The unknown genre is left out, because the library only accepts its own list.
        Assert.Equal(["action", "rpg"], game.GetProperty("genres").EnumerateArray().Select(genre => genre.GetString()!));
        Assert.Equal("https://images.igdb.com/igdb/image/upload/t_cover_big_2x/abc12.jpg", game.GetProperty("coverUrl").GetString());
    }

    [Fact]
    public async Task Game_with_missing_or_strange_details_is_still_usable()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $$$"""
            [{"id":{{{_gameId}}},"name":"{{{new string('x', 300)}}}","first_release_date":999999999999999,"cover":{"image_id":"../../evil?"}},
             {"id":{{{_gameId + 100_000}}}}]
            """;

        var game = Assert.Single(await SearchAsync(owner, "strange"));

        Assert.Equal(200, game.GetProperty("title").GetString()!.Length);
        Assert.Equal("", game.GetProperty("description").GetString());
        Assert.Equal(JsonValueKind.Null, game.GetProperty("releaseDate").ValueKind);
        Assert.Equal(JsonValueKind.Null, game.GetProperty("coverUrl").ValueKind);
    }

    [Fact]
    public async Task Same_title_comes_first_even_when_the_catalogue_sends_it_last()
    {
        var (owner, _) = await SeedUsersAsync();
        var extras = Enumerable.Range(1, 11).Select(number => $"{{\"id\":{_gameId + number * 1000},\"name\":\"Zelda: Wild Extra {number}\"}}");
        _igdb.Games = $"[{string.Join(',', extras)},{{\"id\":{_gameId},\"name\":\"Zelda: Wild\"}}]";

        var games = await SearchAsync(owner, "zelda wild");

        Assert.Equal(10, games.Length);
        Assert.Equal("Zelda: Wild", games[0].GetProperty("title").GetString());
        Assert.Equal("Zelda: Wild Extra 1", games[1].GetProperty("title").GetString());
    }

    [Fact]
    public async Task Title_cannot_change_the_query()
    {
        var (owner, _) = await SeedUsersAsync();

        await SearchAsync(owner, """x"; fields *; where id = 1; \" """);

        var query = Assert.Single(_igdb.Queries);
        Assert.Equal(2, query.Count(character => character == '"'));
        Assert.DoesNotContain('\\', query);
    }

    [Fact]
    public async Task Credentials_are_never_in_the_address_and_the_user_is_not_identified()
    {
        var (owner, _) = await SeedUsersAsync();

        await SearchAsync(owner, "private");

        Assert.All(_igdb.Requests, request =>
        {
            Assert.Equal("", request.Uri.Query);
            Assert.DoesNotContain(owner.Email, request.Body);
        });
    }

    [Fact]
    public async Task Same_search_and_same_token_are_reused()
    {
        var (first, second) = await SeedUsersAsync();

        await SearchAsync(first, "Dave the Diver");
        await SearchAsync(second, "  dave the diver ");
        await SearchAsync(second, "Minecraft");

        Assert.Equal(2, _igdb.Queries.Length);
        Assert.Equal(1, _igdb.TokenRequests);
    }

    [Fact]
    public async Task Rejected_token_is_replaced_once()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $"[{Game("abc12")}]";
        _igdb.NextGamesResponse = () => StubIgdbHandler.Json("{}", HttpStatusCode.Unauthorized);

        Assert.Single(await SearchAsync(owner, "dave"));

        Assert.Equal(2, _igdb.TokenRequests);
        Assert.Equal("Bearer token-2", _igdb.Requests.Last().Authorization);
    }

    [Theory]
    [InlineData("status")]
    [InlineData("network")]
    [InlineData("content")]
    [InlineData("timeout")]
    [InlineData("size")]
    public async Task Failing_catalogue_answers_503_and_the_game_can_be_added_by_hand(string failure)
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.NextGamesResponse = () => failure switch
        {
            "status" => StubIgdbHandler.Json("{}", HttpStatusCode.InternalServerError),
            "network" => throw new HttpRequestException("No network."),
            "timeout" => throw new TaskCanceledException("Too slow."),
            // Valid JSON, so only the limit on the size refuses it.
            "size" => StubIgdbHandler.Json(new string(' ', 4 * 1024 * 1024) + "[]"),
            _ => StubIgdbHandler.Json("<html>"),
        };

        var response = await SendAsync(HttpMethod.Get, Search + "dave", owner);
        var created = await SendAsync(HttpMethod.Post, "/api/library", owner, new { title = "Dave" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("catalog_unavailable", (await ReadAsync(response)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        // A failure is not remembered.
        Assert.Empty(await SearchAsync(owner, "dave"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("%20%20")]
    [InlineData("a%00b")]
    public async Task Invalid_title_is_rejected(string title)
    {
        var (owner, _) = await SeedUsersAsync();

        var response = await SendAsync(HttpMethod.Get, Search + title, owner);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Empty(_igdb.Requests);
    }

    [Fact]
    public async Task Chosen_game_gives_its_cover_to_the_library_entry()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $"[{Game("abc12")}]";
        await SearchAsync(owner, "dave");

        var created = await ReadAsync(await SendAsync(HttpMethod.Post, "/api/library", owner, new { title = "My Dave", catalogId = _gameId }));
        var id = created.GetProperty("id").GetInt32();
        var queries = _igdb.Queries.Length;
        var read = await ReadAsync(await SendAsync(HttpMethod.Get, $"/api/library/{id}", owner));
        var listed = (await ReadAsync(await SendAsync(HttpMethod.Get, "/api/library", owner))).GetProperty("items")[0];

        Assert.All(new[] { created, read, listed }, game =>
        {
            Assert.Equal("My Dave", game.GetProperty("title").GetString());
            Assert.Equal(_gameId, game.GetProperty("catalogId").GetInt32());
            Assert.EndsWith("/abc12.jpg", game.GetProperty("coverUrl").GetString());
        });
        // The search already brought the game, and the library reads only our database.
        Assert.Equal(1, queries);
        Assert.Equal(1, _igdb.Queries.Length);
    }

    [Fact]
    public async Task Later_changes_keep_the_link_and_an_own_image_wins_over_the_catalogue()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $"[{Game("abc12")}]";
        var created = await ReadAsync(await SendAsync(HttpMethod.Post, "/api/library", owner, new { title = "Dave", catalogId = _gameId }));

        var id = created.GetProperty("id").GetInt32();

        var edited = await ReadAsync(await SendAsync(HttpMethod.Put, $"/api/library/{id}/status", owner, new { status = "finished" }));

        Assert.Equal(_gameId, edited.GetProperty("catalogId").GetInt32());
        Assert.EndsWith("/abc12.jpg", edited.GetProperty("coverUrl").GetString());
        Assert.False(edited.GetProperty("hasOwnCover").GetBoolean());

        using var request = CreateAuthorizedRequest(HttpMethod.Put, $"/api/library/{id}/cover", owner);
        request.Content = new MultipartFormDataContent { { new ByteArrayContent([0xFF, 0xD8, 0xFF, 0xE0]), "file", "a.jpg" } };
        var covered = await ReadAsync(await Client.SendAsync(request, Token));

        Assert.StartsWith($"/library/{id}/cover/", covered.GetProperty("coverUrl").GetString());
        Assert.True(covered.GetProperty("hasOwnCover").GetBoolean());
        Assert.Equal(_gameId, covered.GetProperty("catalogId").GetInt32());
    }

    [Fact]
    public async Task Game_that_the_catalogue_does_not_have_is_refused()
    {
        var (owner, _) = await SeedUsersAsync();

        var response = await SendAsync(HttpMethod.Post, "/api/library", owner, new { title = "Dave", catalogId = _gameId });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("catalog_game_not_found", (await ReadAsync(response)).GetProperty("code").GetString());
        await using var context = CreateContext();
        Assert.False(await context.LibraryEntries.AnyAsync(entry => entry.UserId == owner.Id, Token));
    }

    [Fact]
    public async Task Two_people_can_add_the_same_new_game_at_the_same_time()
    {
        var (first, second) = await SeedUsersAsync();
        _igdb.Games = $"[{Game("abc12")}]";

        var responses = await Task.WhenAll(new[] { first, second }.Select(user =>
            SendAsync(HttpMethod.Post, "/api/library", user, new { title = "Dave", catalogId = _gameId })));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.Created, response.StatusCode));
    }

    [Fact]
    public async Task Old_covers_are_refreshed_and_a_failure_keeps_the_previous_one()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $"[{Game("old1")}]";
        await SendAsync(HttpMethod.Post, "/api/library", owner, new { title = "Dave", catalogId = _gameId });
        await using (var context = CreateContext())
        {
            await context.CatalogGames.Where(game => game.Id == _gameId).ExecuteUpdateAsync(
                update => update.SetProperty(game => game.RefreshedAt, DateTime.UtcNow.AddDays(-8)), Token);
        }

        _igdb.NextGamesResponse = () => StubIgdbHandler.Json("{}", HttpStatusCode.InternalServerError);
        await Assert.ThrowsAsync<CatalogUnavailableException>(RefreshAsync);
        Assert.Equal("old1", await CoverAsync());

        _igdb.Games = $"[{Game("new1")}]";
        await RefreshAsync();
        Assert.Equal("new1", await CoverAsync());

        // Nothing is old any more, so there is nothing to ask.
        var queries = _igdb.Queries.Length;
        await RefreshAsync();
        Assert.Equal(queries, _igdb.Queries.Length);
    }

    [Fact]
    public async Task Chosen_game_is_kept_with_its_traits_which_are_not_shown()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $"[{Game("abc12")}]";

        var found = Assert.Single(await SearchAsync(owner, "dave"));
        var created = await SendAsync(HttpMethod.Post, "/api/library", owner, new { title = "Dave", catalogId = _gameId });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.False(found.TryGetProperty("traits", out _));
        Assert.Equal(["indie", "action"], (await TraitsAsync())!.Tags);
        Assert.All(
            ["genres.slug", "themes.slug", "player_perspectives.slug", "collections", "involved_companies.developer",
                "involved_companies.company.country", "total_rating", "total_rating_count"],
            field => Assert.Contains($",{field}", Assert.Single(_igdb.Queries)));
    }

    [Fact]
    public async Task Refresher_reads_the_missing_traits_once()
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $"[{Game("abc12")}]";
        await SendAsync(HttpMethod.Post, "/api/library", owner, new { title = "Dave", catalogId = _gameId });
        await ForgetTraitsAsync();
        var queries = _igdb.Queries.Length;

        await RefreshAsync();
        await RefreshAsync();

        Assert.Equal(queries + 1, _igdb.Queries.Length);
        Assert.Equal(["indie", "action"], (await TraitsAsync())!.Tags);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Game_that_left_IGDB_keeps_its_traits_or_gets_empty_ones(bool hadTraits)
    {
        var (owner, _) = await SeedUsersAsync();
        _igdb.Games = $"[{Game("abc12")}]";
        await SendAsync(HttpMethod.Post, "/api/library", owner, new { title = "Dave", catalogId = _gameId });
        if (hadTraits)
        {
            await using var context = CreateContext();
            await context.CatalogGames.Where(game => game.Id == _gameId).ExecuteUpdateAsync(
                update => update.SetProperty(game => game.RefreshedAt, DateTime.UtcNow.AddDays(-8)), Token);
        }
        else
        {
            await ForgetTraitsAsync();
        }

        _igdb.Games = "[]";
        await RefreshAsync();
        var queries = _igdb.Requests.Count;
        await RefreshAsync();

        Assert.Equal(queries, _igdb.Requests.Count);
        var traits = await TraitsAsync();
        Assert.NotNull(traits);
        Assert.Equal(hadTraits ? ["indie", "action"] : Array.Empty<string>(), traits.Tags);
    }

    private async Task ForgetTraitsAsync()
    {
        await using var context = CreateContext();
        await context.Database.ExecuteSqlAsync($"""UPDATE "CatalogGames" SET "Traits" = NULL WHERE "Id" = {_gameId}""", Token);
    }

    private async Task<CatalogTraits?> TraitsAsync()
    {
        await using var context = CreateContext();
        return (await context.CatalogGames.SingleAsync(game => game.Id == _gameId, Token)).Traits;
    }

    [Theory]
    [InlineData("", "", true)]
    [InlineData("id", "secret", true)]
    [InlineData("id", "", false)]
    [InlineData("", "secret", false)]
    public void Credentials_are_both_present_or_both_absent(string id, string secret, bool valid)
    {
        var result = new CatalogOptionsValidator().Validate(null, new CatalogOptions { ClientId = id, ClientSecret = secret });

        Assert.Equal(valid, result.Succeeded);
        Assert.DoesNotContain("secret=", result.FailureMessage ?? "");
    }

    private string Game(string cover) => $$$"""
        {"id":{{{_gameId}}},"name":"Dave the Diver","summary":"Sushi and fish.","first_release_date":1687910400,
         "genres":[{"id":12,"name":"Role-playing (RPG)"},{"id":32,"name":"Indie","slug":"indie"}],"themes":[{"id":1,"name":"Action","slug":"action"}],
         "cover":{"id":5,"image_id":"{{{cover}}}"}}
        """;

    private async Task RefreshAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CatalogRefresher>().RefreshOldAsync(Token);
    }

    private async Task<string?> CoverAsync()
    {
        await using var context = CreateContext();
        return (await context.CatalogGames.SingleAsync(game => game.Id == _gameId, Token)).CoverImageId;
    }

    private async Task<JsonElement[]> SearchAsync(User user, string title)
    {
        var response = await SendAsync(HttpMethod.Get, Search + Uri.EscapeDataString(title), user);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await ReadAsync(response)).EnumerateArray().ToArray();
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string uri, User user, object? body = null)
    {
        using var request = CreateAuthorizedRequest(method, uri, user);
        request.Content = body is null ? null : JsonContent.Create(body);
        return await Client.SendAsync(request, Token);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);
}

/// <summary>Without credentials the site works and only the catalogue is off.</summary>
public sealed class CatalogWithoutCredentialsTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    public CatalogWithoutCredentialsTests(PostgreSqlFixture database) : base(database)
    {
    }

    [Fact]
    public async Task Search_answers_503()
    {
        var (owner, _) = await SeedUsersAsync();
        using var request = CreateAuthorizedRequest(HttpMethod.Get, "/api/catalog/games?title=dave", owner);

        var response = await Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
