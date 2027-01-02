#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Features.Steam;
using GameSphere_backend.Interfaces;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Catalog;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Steam;

public sealed partial class SteamTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    private const string SteamId = "76561197960287930";
    private readonly StubSteamHandler _steam = new();
    private static int _lastCatalogId = 910_000;
    private readonly StubIgdbHandler _igdb = new();
    private readonly int _catalogId = Interlocked.Increment(ref _lastCatalogId);

    public SteamTests(PostgreSqlFixture database) : base(database)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.Configure<SteamOptions>(options =>
        {
            options.ApiKey = "test-key";
            options.SiteUrl = "https://games.example.test";
        });
        services.AddHttpClient(SteamClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _steam);
        services.Configure<CatalogOptions>(options =>
        {
            options.ClientId = "test-client";
            options.ClientSecret = "test-secret";
        });
        services.AddHttpClient(IgdbClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _igdb);
        ConfigureAchievementServices(services);
    }

    [Fact]
    public async Task Linking_goes_through_steam_and_is_confirmed_with_it()
    {
        var (owner, other) = await SeedUsersAsync();
        var address = await StartAsync(owner);

        Assert.Equal("steamcommunity.com", address.Host);
        var sent = QueryHelpers.ParseQuery(address.Query);
        Assert.StartsWith("https://games.example.test/profile/steam?state=", sent["openid.return_to"].ToString());
        Assert.Equal(HttpStatusCode.NoContent, (await ConfirmAsync(owner, Answer(address))).StatusCode);

        Assert.True((await StatusAsync(owner)).GetProperty("isLinked").GetBoolean());
        Assert.False((await StatusAsync(other)).GetProperty("isLinked").GetBoolean());
        var check = Assert.Single(_steam.Requests);
        Assert.Contains("openid.mode=check_authentication", check.Body);
        Assert.Null(check.Key);
    }

    [Theory]
    [InlineData("openid.claimed_id", "https://evil.example/openid/id/76561197960287930")]
    [InlineData("openid.claimed_id", "https://steamcommunity.com/openid/id/76561197960287930/../1")]
    [InlineData("openid.op_endpoint", "https://evil.example/openid/login")]
    [InlineData("openid.return_to", "https://evil.example/profile/steam")]
    [InlineData("openid.signed", "signed,op_endpoint,return_to")]
    [InlineData("openid.mode", "cancel")]
    [InlineData("state", "made-up")]
    public async Task Changed_answers_are_refused_without_asking_steam(string name, string value)
    {
        var (owner, _) = await SeedUsersAsync();
        var answer = Answer(await StartAsync(owner));
        answer[name] = value;

        await AssertProblemAsync(await ConfirmAsync(owner, answer), HttpStatusCode.BadRequest, "steam_link_invalid");

        Assert.Empty(_steam.Requests);
        Assert.False((await StatusAsync(owner)).GetProperty("isLinked").GetBoolean());
    }

    [Fact]
    public async Task Answer_of_another_user_or_not_confirmed_by_steam_is_refused()
    {
        var (owner, other) = await SeedUsersAsync();
        var answer = Answer(await StartAsync(other));
        await AssertProblemAsync(await ConfirmAsync(owner, answer), HttpStatusCode.BadRequest, "steam_link_invalid");
        Assert.Empty(_steam.Requests);

        _steam.ConfirmsLogin = false;
        await AssertProblemAsync(await ConfirmAsync(other, answer), HttpStatusCode.BadRequest, "steam_link_invalid");
        Assert.False((await StatusAsync(other)).GetProperty("isLinked").GetBoolean());
    }

    [Fact]
    public async Task Sync_fills_the_hours_of_games_with_the_same_title()
    {
        var (owner, other) = await SeedUsersAsync();
        var dave = await CreateGameAsync(owner, "Dave the Diver");
        var celeste = await CreateGameAsync(owner, "Celeste");
        var foreign = await CreateGameAsync(other, "Dave the Diver");
        await SendAsync(owner, HttpMethod.Put, $"/api/library/{celeste}/hours", new { minutes = 60 });
        _steam.Games = [(1868140, "DAVE THE DIVER™", 2460), (504230, "Celeste", 1200), (7, "Not in the library", 5)];
        await LinkAsync(owner);

        var result = await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));

        Assert.Equal(2, result.GetProperty("updated").GetInt32());
        AssertPlayTime(await GameAsync(owner, dave), 2460, "steam", ("steam", 2460));
        // The source chosen before still counts, and the two are never added.
        AssertPlayTime(await GameAsync(owner, celeste), 60, "manual", ("manual", 60), ("steam", 1200));
        AssertPlayTime(await GameAsync(other, foreign), null, null);
        var request = _steam.Requests.Last();
        Assert.Equal("api.steampowered.com", request.Uri.Host);
        Assert.Equal("test-key", request.Key);
        Assert.DoesNotContain("test-key", request.Uri.ToString());
    }

    [Fact]
    public async Task Owner_chooses_which_hours_count()
    {
        var (owner, other) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Celeste");
        await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours", new { minutes = 60 });
        await AssertProblemAsync(await ChooseSourceAsync(owner, game, "steam"), HttpStatusCode.BadRequest, "hours_source_missing");
        _steam.Games = [(504230, "Celeste", 1200)];
        await LinkAsync(owner);
        await SendAsync(owner, HttpMethod.Post, "/api/steam/sync");

        AssertPlayTime(await ReadAsync(await ChooseSourceAsync(owner, game, "steam")), 1200, "steam", ("manual", 60), ("steam", 1200));
        _steam.Games = [(504230, "Celeste", 1260)];
        await SendAsync(owner, HttpMethod.Post, "/api/steam/sync");

        AssertPlayTime(await GameAsync(owner, game), 1260, "steam", ("manual", 60), ("steam", 1260));
        Assert.Equal(HttpStatusCode.NotFound, (await ChooseSourceAsync(other, game, "manual")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours/source", new { })).StatusCode);
    }

    [Fact]
    public async Task Older_hours_that_arrive_late_do_not_replace_the_chosen_game()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "RDR2");
        _steam.Games = [(1174180, "Red Dead Redemption 2", 7000)];
        await LinkAsync(owner);
        var typedAt = DateTime.UtcNow.AddHours(-1).ToString("O");
        await ReadAsync(await ChooseGameAsync(owner, game, 1174180));

        var response = await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours?changedAt={Uri.EscapeDataString(typedAt)}", new { minutes = 500 });

        await AssertProblemAsync(response, HttpStatusCode.Conflict, "change_outdated");
        AssertPlayTime(await GameAsync(owner, game), 7000, "steam", ("steam", 7000));
    }

    [Fact]
    public async Task Game_with_another_title_can_be_chosen_and_stays_chosen()
    {
        var (owner, other) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "RDR2");
        _steam.Games = [(1174180, "Red Dead Redemption 2", 7000), (10, "Counter-Strike", 9000)];
        await LinkAsync(owner);

        var names = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/steam/games"))).EnumerateArray().Select(item => item.GetProperty("name").GetString());
        Assert.Equal(["Counter-Strike", "Red Dead Redemption 2"], names);
        AssertPlayTime(await ReadAsync(await ChooseGameAsync(owner, game, 1174180)), 7000, "steam", ("steam", 7000));
        await AssertProblemAsync(await ChooseGameAsync(owner, game, 999), HttpStatusCode.BadRequest, "steam_game_not_found");
        await AssertProblemAsync(await ChooseGameAsync(other, game, 10), HttpStatusCode.NotFound, "game_not_found");

        _steam.Games = [(1174180, "Red Dead Redemption 2", 7100)];
        await SendAsync(owner, HttpMethod.Post, "/api/steam/sync");
        AssertPlayTime(await GameAsync(owner, game), 7100, "steam", ("steam", 7100));
    }

    [Fact]
    public async Task Failures_are_explained_and_keep_the_hours()
    {
        var (owner, _) = await SeedUsersAsync();
        await AssertProblemAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"), HttpStatusCode.Conflict, "steam_not_linked");
        var game = await CreateGameAsync(owner, "Celeste");
        _steam.Games = [(504230, "Celeste", 1200)];
        await LinkAsync(owner);
        await SendAsync(owner, HttpMethod.Post, "/api/steam/sync");

        _steam.Games = null;
        await AssertProblemAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"), HttpStatusCode.Conflict, "steam_private");
        _steam.Status = HttpStatusCode.InternalServerError;
        await AssertProblemAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"), HttpStatusCode.ServiceUnavailable, "steam_unavailable");

        AssertPlayTime(await GameAsync(owner, game), 1200, "steam", ("steam", 1200));
    }

    [Fact]
    public async Task Unlinking_deletes_what_came_from_steam()
    {
        var (owner, _) = await SeedUsersAsync();
        var typed = await CreateGameAsync(owner, "Celeste");
        var only = await CreateGameAsync(owner, "Hades");
        await SendAsync(owner, HttpMethod.Put, $"/api/library/{typed}/hours", new { minutes = 60 });
        _steam.Games = [(504230, "Celeste", 1200), (1145360, "Hades", 300)];
        await LinkAsync(owner);
        await SendAsync(owner, HttpMethod.Post, "/api/steam/sync");
        await ChooseSourceAsync(owner, typed, "steam");

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, HttpMethod.Delete, "/api/steam")).StatusCode);

        AssertPlayTime(await GameAsync(owner, typed), 60, "manual", ("manual", 60));
        AssertPlayTime(await GameAsync(owner, only), null, null);
        await using var context = CreateContext();
        Assert.False(await context.SteamAccounts.AnyAsync(account => account.UserId == owner.Id, Token));
        Assert.False(await context.LibraryEntries.AnyAsync(entry => entry.UserId == owner.Id && entry.SteamAppId != null, Token));
    }

    [Fact]
    public async Task Hours_update_on_their_own_only_when_it_is_time()
    {
        var (owner, other) = await SeedUsersAsync();
        await using (var clean = CreateContext())
        {
            await clean.SteamAccounts.ExecuteDeleteAsync(Token);
        }

        var game = await CreateGameAsync(owner, "Celeste");
        _steam.Games = [(504230, "Celeste", 1200)];
        await LinkAsync(owner);
        await LinkAsync(other);
        await using (var context = CreateContext())
        {
            await context.Users.Where(user => user.Id == other.Id).ExecuteUpdateAsync(set => set.SetProperty(user => user.isActive, false), Token);
        }

        _steam.Requests.Clear();
        await UpdateOldAsync();
        await UpdateOldAsync();

        // Once for the owner, and never for the deactivated account.
        Assert.Single(_steam.Requests);
        AssertPlayTime(await GameAsync(owner, game), 1200, "steam", ("steam", 1200));

        // A game added after the last reading does not wait for the next one.
        var added = await CreateGameAsync(owner, "Hades");
        _steam.Games = [(504230, "Celeste", 1200), (1145360, "Hades", 300)];
        await UpdateOldAsync();
        AssertPlayTime(await GameAsync(owner, added), 300, "steam", ("steam", 300));
    }

    [Fact]
    public async Task Several_games_are_imported_at_once_with_details_and_hours()
    {
        var (owner, other) = await SeedUsersAsync();
        await CreateGameAsync(owner, "Celeste");
        _steam.Games = [(1868140, "DAVE THE DIVER™", 2460), (504230, "Celeste", 1200), (7, "Only on Steam", 0), (10, "Not chosen", 5)];
        _igdb.Games = """[{"uid":"1868140","game":{"id":900001,"name":"Dave the Diver","summary":"Sushi.","first_release_date":1687910400,"genres":[{"name":"Adventure","slug":"adventure"}],"cover":{"image_id":"abc12"},"collections":[5]}},{"uid":"x"}]""";
        await LinkAsync(owner);
        var listed = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/steam/games"))).EnumerateArray()
            .Where(game => game.GetProperty("isInLibrary").GetBoolean()).Select(game => game.GetProperty("appId").GetInt32());
        Assert.Equal([504230], listed);

        var result = await ReadAsync(await ImportAsync(owner, 1868140, 504230, 7, 999));

        Assert.Equal((2, 1), (result.GetProperty("added").GetInt32(), result.GetProperty("skipped").GetInt32()));
        var games = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library?sort=title"))).GetProperty("items").EnumerateArray().ToList();
        Assert.Equal(["Celeste", "Dave the Diver", "Only on Steam"], games.Select(game => game.GetProperty("title").GetString()));
        Assert.Equal("Sushi.", games[1].GetProperty("description").GetString());
        Assert.Contains("abc12", games[1].GetProperty("coverUrl").GetString());
        AssertPlayTime(games[1], 2460, "steam", ("steam", 2460));
        AssertPlayTime(games[2], 0, "steam", ("steam", 0));
        Assert.Contains("\"1868140\"", Assert.Single(_igdb.Queries));
        Assert.Contains(",game.involved_companies.company.country,", _igdb.Queries[0]);
        await using (var context = CreateContext())
        {
            var traits = (await context.CatalogGames.SingleAsync(game => game.Id == 900001, Token)).Traits!;
            Assert.Equal(["adventure"], traits.Tags);
            Assert.Equal([5], traits.Collections);
        }

        Assert.Equal(0, (await ReadAsync(await SendAsync(other, HttpMethod.Get, "/api/library"))).GetProperty("total").GetInt32());

        // Sending the same choice again adds nothing.
        Assert.Equal(0, (await ReadAsync(await ImportAsync(owner, 1868140, 7))).GetProperty("added").GetInt32());
    }

    [Fact]
    public async Task Editions_with_the_same_catalogue_title_keep_their_steam_name()
    {
        var (owner, _) = await SeedUsersAsync();
        _steam.Games = [(1, "Skyrim", 10), (2, "Skyrim Special Edition", 20)];
        _igdb.Games = """[{"uid":"1","game":{"id":900002,"name":"Skyrim"}},{"uid":"2","game":{"id":900002,"name":"Skyrim"}}]""";
        await LinkAsync(owner);

        Assert.Equal(2, (await ReadAsync(await ImportAsync(owner, 1, 2))).GetProperty("added").GetInt32());

        var games = (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library?sort=title"))).GetProperty("items").EnumerateArray();
        Assert.Equal(["Skyrim", "Skyrim Special Edition"], games.Select(game => game.GetProperty("title").GetString()));
    }

    [Fact]
    public async Task Import_that_cannot_be_complete_adds_nothing()
    {
        var (owner, _) = await SeedUsersAsync();
        await AssertProblemAsync(await ImportAsync(owner, 1), HttpStatusCode.Conflict, "steam_not_linked");
        _steam.Games = [(1, "Hades", 10)];
        await LinkAsync(owner);

        _igdb.NextGamesResponse = () => StubIgdbHandler.Json("{}", HttpStatusCode.InternalServerError);
        await AssertProblemAsync(await ImportAsync(owner, 1), HttpStatusCode.ServiceUnavailable, "catalog_unavailable");
        await AssertProblemAsync(await ImportAsync(owner, 999), HttpStatusCode.BadRequest, "steam_game_not_found");
        Assert.Equal(HttpStatusCode.BadRequest, (await ImportAsync(owner)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await ImportAsync(owner, Enumerable.Range(1, 101).ToArray())).StatusCode);

        Assert.Equal(0, (await ReadAsync(await SendAsync(owner, HttpMethod.Get, "/api/library"))).GetProperty("total").GetInt32());
    }

    [Fact]
    public async Task Account_that_always_fails_does_not_stop_the_others()
    {
        var (owner, other) = await SeedUsersAsync();
        await using var context = CreateContext();
        await context.SteamAccounts.ExecuteDeleteAsync(Token);
        await LinkAsync(owner);
        await LinkAsync(other);

        _steam.Status = HttpStatusCode.InternalServerError;
        await UpdateOldAsync();
        _steam.Status = HttpStatusCode.OK;
        await UpdateOldAsync();

        var synced = await context.SteamAccounts.CountAsync(account => account.SyncedAt != null, Token);
        var checkedAccounts = await context.SteamAccounts.CountAsync(account => account.CheckedAt != null, Token);
        Assert.Equal((1, 2), (synced, checkedAccounts));
    }

    [Fact]
    public async Task Deleted_account_leaves_no_steam_link()
    {
        var (owner, _) = await SeedUsersAsync();
        await LinkAsync(owner);
        await using var context = CreateContext();
        await context.Users.Where(user => user.Id == owner.Id).ExecuteUpdateAsync(
            set => set.SetProperty(user => user.isActive, false).SetProperty(user => user.DeactivatedAt, DateTime.UtcNow.AddDays(-31)), Token);

        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IAccountAnonymizer>().AnonymizeExpiredAccountsAsync(DateTime.UtcNow, Token);

        Assert.False(await context.SteamAccounts.AnyAsync(account => account.UserId == owner.Id, Token));
    }

    // Criteria 27 and 28 with Steam hours.
    [Fact]
    public async Task Import_gives_the_hour_achievements_of_the_catalogue_game()
    {
        var (owner, _) = await SeedUsersAsync();
        _steam.Games = [(77, "Hades", 31 * 60)];
        _igdb.Games = $$$"""[{"uid":"77","game":{"id":{{{_catalogId}}},"name":"Hades"}}]""";
        _igdb.Times = $$"""[{"game_id":{{_catalogId}},"completely":72000}]""";
        await LinkAsync(owner);

        await ReadAsync(await ImportAsync(owner, 77));

        var game = await OnlyGameAsync(owner);
        Assert.Equal([2, 5, 10, 30], await DoneAsync(owner, game));
        Assert.Equal(200, await XpAsync(owner));
    }

    [Fact]
    public async Task Refresh_gives_the_hour_achievements_when_the_hours_grow()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, $"Celeste {_catalogId}");
        _steam.Games = [(504230, $"Celeste {_catalogId}", 5 * 60)];
        await LinkAsync(owner);
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        Assert.Empty(await DoneAsync(owner, game));

        _steam.Games = [(504230, $"Celeste {_catalogId}", 31 * 60)];
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));

        Assert.Equal([10, 30], await DoneAsync(owner, game));
        Assert.Equal(100, await XpAsync(owner));
    }

    [Fact]
    public async Task Refresh_takes_back_the_hour_achievements_when_the_hours_go_down()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, $"Celeste {_catalogId}");
        _steam.Games = [(504230, $"Celeste {_catalogId}", 31 * 60)];
        await LinkAsync(owner);
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        Assert.Equal([10, 30], await DoneAsync(owner, game));

        _steam.Games = [(504230, $"Celeste {_catalogId}", 11 * 60)];
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));

        Assert.Equal([10], await DoneAsync(owner, game));
        Assert.Equal(50, await XpAsync(owner));
    }

    [Fact]
    public async Task Unlinking_takes_back_the_hour_achievements_with_their_xp()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, $"Hades {_catalogId}");
        _steam.Games = [(1145360, $"Hades {_catalogId}", 31 * 60)];
        await LinkAsync(owner);
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        Assert.Equal(100, await XpAsync(owner));

        await SendAsync(owner, HttpMethod.Delete, "/api/steam");

        Assert.Empty(await DoneAsync(owner, game));
        Assert.Equal(0, await XpAsync(owner));
    }

    [Fact]
    public async Task Switching_the_counted_source_to_lower_hours_takes_the_achievements_back()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, $"Celeste {_catalogId}");
        _steam.Games = [(504230, $"Celeste {_catalogId}", 11 * 60)];
        await LinkAsync(owner);
        await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours", new { minutes = 31 * 60 });
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        Assert.Equal([10, 30], await DoneAsync(owner, game));

        await ReadAsync(await ChooseSourceAsync(owner, game, "steam"));

        Assert.Equal([10], await DoneAsync(owner, game));
        Assert.Equal(50, await XpAsync(owner));
    }

    [Fact]
    public async Task Switching_the_counted_source_to_higher_hours_gives_the_achievements()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, $"Celeste {_catalogId}");
        _steam.Games = [(504230, $"Celeste {_catalogId}", 31 * 60)];
        await LinkAsync(owner);
        await SendAsync(owner, HttpMethod.Put, $"/api/library/{game}/hours", new { minutes = 11 * 60 });
        await ReadAsync(await SendAsync(owner, HttpMethod.Post, "/api/steam/sync"));
        Assert.Equal([10], await DoneAsync(owner, game));

        await ReadAsync(await ChooseSourceAsync(owner, game, "steam"));

        Assert.Equal([10, 30], await DoneAsync(owner, game));
        Assert.Equal(100, await XpAsync(owner));
    }

    private async Task UpdateOldAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SteamService>().SyncOldAsync(Token);
    }

    private async Task LinkAsync(User user) =>
        Assert.Equal(HttpStatusCode.NoContent, (await ConfirmAsync(user, Answer(await StartAsync(user)))).StatusCode);

    private async Task<Uri> StartAsync(User user) =>
        new((await ReadAsync(await SendAsync(user, HttpMethod.Post, "/api/steam/link"))).GetProperty("url").GetString()!);

    private Task<HttpResponseMessage> ConfirmAsync(User user, Dictionary<string, string> answer) =>
        SendAsync(user, HttpMethod.Post, "/api/steam/link/confirm", answer);

    /// <summary>What the browser brings back when the user accepts in Steam.</summary>
    private static Dictionary<string, string> Answer(Uri address, string steamId = SteamId)
    {
        var returnTo = QueryHelpers.ParseQuery(address.Query)["openid.return_to"].ToString();
        return new Dictionary<string, string>
        {
            ["state"] = QueryHelpers.ParseQuery(new Uri(returnTo).Query)["state"].ToString(),
            ["openid.ns"] = "http://specs.openid.net/auth/2.0",
            ["openid.mode"] = "id_res",
            ["openid.op_endpoint"] = "https://steamcommunity.com/openid/login",
            ["openid.claimed_id"] = $"https://steamcommunity.com/openid/id/{steamId}",
            ["openid.identity"] = $"https://steamcommunity.com/openid/id/{steamId}",
            ["openid.return_to"] = returnTo,
            ["openid.response_nonce"] = "2026-12-21T10:00:00Zabc",
            ["openid.assoc_handle"] = "1234567890",
            ["openid.signed"] = "signed,op_endpoint,claimed_id,identity,return_to,response_nonce,assoc_handle",
            ["openid.sig"] = "c2lnbmF0dXJl",
        };
    }

    private async Task<JsonElement> StatusAsync(User user) => await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/steam"));

    private Task<HttpResponseMessage> ImportAsync(User user, params int[] appIds) =>
        SendAsync(user, HttpMethod.Post, "/api/steam/import", new { appIds });

    private Task<HttpResponseMessage> ChooseSourceAsync(User user, int game, string source) =>
        SendAsync(user, HttpMethod.Put, $"/api/library/{game}/hours/source", new { source });

    private Task<HttpResponseMessage> ChooseGameAsync(User user, int game, int appId) =>
        SendAsync(user, HttpMethod.Put, $"/api/steam/games/{appId}/library/{game}");

    private async Task<int> OnlyGameAsync(User user) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/library"))).GetProperty("items").EnumerateArray().Single().GetProperty("id").GetInt32();

    private async Task<List<int>> DoneAsync(User user, int game) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}/achievements"))).GetProperty("items").EnumerateArray()
            .Where(item => item.GetProperty("metric").GetString() == "hours" && item.GetProperty("state").GetString() == "done")
            .Select(item => item.GetProperty("target").GetInt32()).ToList();

    private async Task<int> XpAsync(User user) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Get, "/api/library/progress"))).GetProperty("xp").GetInt32();

    private async Task<int> CreateGameAsync(User user, string title) =>
        (await ReadAsync(await SendAsync(user, HttpMethod.Post, "/api/library", new { title }))).GetProperty("id").GetInt32();

    private async Task<JsonElement> GameAsync(User user, int game) => await ReadAsync(await SendAsync(user, HttpMethod.Get, $"/api/library/{game}"));

    private async Task<HttpResponseMessage> SendAsync(User user, HttpMethod method, string uri, object? body = null)
    {
        using var request = CreateAuthorizedRequest(method, uri, user);
        request.Content = body is null ? null : JsonContent.Create(body);
        return await Client.SendAsync(request, Token);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync(Token)}");
        return await response.Content.ReadFromJsonAsync<JsonElement>(Token);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("code").GetString());
    }

    private static void AssertPlayTime(JsonElement game, int? minutes, string? selected, params (string Source, int Minutes)[] sources)
    {
        var playTime = game.GetProperty("playTime");
        Assert.Equal(minutes, playTime.GetProperty("minutes").Deserialize<int?>());
        Assert.Equal(selected, playTime.GetProperty("selectedSource").GetString());
        Assert.Equal(sources, playTime.GetProperty("sources").EnumerateArray().Select(item => (item.GetProperty("source").GetString()!, item.GetProperty("minutes").GetInt32())));
    }
}
