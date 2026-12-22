#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Data;
using GameSphere_backend.Interfaces;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Services;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Xunit;

namespace GameSphere_backend.Tests.Library;

/// <summary>Status, colour, review and own image of one game.</summary>
public sealed class GamePageTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    private const int MaxCoverBytes = 5 * 1024 * 1024;

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];
    private static readonly byte[] Webp = [.. "RIFF"u8, 4, 0, 0, 0, .. "WEBPVP8 "u8];

    public GamePageTests(PostgreSqlFixture database) : base(database)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("backlog")]
    [InlineData("playing")]
    [InlineData("paused")]
    [InlineData("finished")]
    [InlineData("completed")]
    [InlineData("abandoned")]
    [InlineData("archived")]
    public async Task Every_status_can_be_chosen_and_filtered(string status)
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var response = await SendAsync(HttpMethod.Put, $"/api/library/{game}/status", owner, new { status });

        Assert.Equal(status, (await OkAsync(response)).GetProperty("status").GetString());
        var list = await OkAsync(await SendAsync(HttpMethod.Get, $"/api/library?status={status}", owner));
        Assert.Equal(1, list.GetProperty("total").GetInt32());
    }

    [Theory]
    [InlineData("status", "{}")]
    [InlineData("status", """{"status":null}""")]
    [InlineData("status", """{"status":99}""")]
    [InlineData("status", """{"status":"done"}""")]
    [InlineData("color", "{}")]
    [InlineData("color", """{"color":null}""")]
    [InlineData("color", """{"color":99}""")]
    [InlineData("color", """{"color":"#ff0000"}""")]
    [InlineData("review", "{}")]
    [InlineData("review", """{"text":"Good"}""")]
    [InlineData("review", """{"score":null}""")]
    [InlineData("review", """{"score":-1}""")]
    [InlineData("review", """{"score":11}""")]
    [InlineData("review", """{"score":7.5}""")]
    [InlineData("review", """{"score":7,"text":"a\u0000b"}""")]
    public async Task Invalid_change_is_refused(string part, string body)
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        using var request = CreateAuthorizedRequest(HttpMethod.Put, $"/api/library/{game}/{part}", owner);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");

        Assert.Equal(HttpStatusCode.BadRequest, (await Client.SendAsync(request, Token)).StatusCode);

        var stored = await GameAsync(owner, game);
        Assert.Equal("playing", stored.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, stored.GetProperty("review").ValueKind);
    }

    [Fact]
    public async Task The_old_change_of_every_field_is_gone()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var response = await SendAsync(HttpMethod.Put, $"/api/library/{game}", owner, new { title = "Another", description = "x" });

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal("Minecraft", (await GameAsync(owner, game)).GetProperty("title").GetString());
    }

    [Fact]
    public async Task Status_and_colour_changed_together_are_both_kept()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        for (var round = 0; round < 8; round++)
        {
            var (status, color) = round % 2 == 0 ? ("paused", "red") : ("finished", "pink");

            var responses = await Task.WhenAll(
                SendAsync(HttpMethod.Put, $"/api/library/{game}/status", owner, new { status }),
                SendAsync(HttpMethod.Put, $"/api/library/{game}/color", owner, new { color }));

            Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
            var stored = await GameAsync(owner, game);
            Assert.Equal((status, color), (stored.GetProperty("status").GetString(), stored.GetProperty("cardColor").GetString()));
        }
    }

    [Fact]
    public async Task Review_is_saved_changed_and_deleted()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        var path = $"/api/library/{game}/review";

        var first = (await OkAsync(await SendAsync(HttpMethod.Put, path, owner, new { score = 0, text = new string('a', 4000) }))).GetProperty("review");
        Assert.Equal(0, first.GetProperty("score").GetInt32());
        Assert.Equal(4000, first.GetProperty("text").GetString()!.Length);
        Assert.True(first.GetProperty("reviewedAt").GetDateTime() > DateTime.UtcNow.AddMinutes(-1));

        await OkAsync(await SendAsync(HttpMethod.Put, path, owner, new { score = 10 }));
        var changed = (await GameAsync(owner, game)).GetProperty("review");
        Assert.Equal((10, ""), (changed.GetProperty("score").GetInt32(), changed.GetProperty("text").GetString()));

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Put, path, owner, new { score = 5, text = new string('a', 4001) })).StatusCode);

        var deleted = await OkAsync(await SendAsync(HttpMethod.Delete, path, owner));
        Assert.Equal(JsonValueKind.Null, deleted.GetProperty("review").ValueKind);
    }

    [Fact]
    public async Task Another_user_cannot_see_or_change_any_of_it()
    {
        var (owner, other) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await OkAsync(await SendAsync(HttpMethod.Put, $"/api/library/{game}/review", owner, new { score = 8 }));
        var cover = (await OkAsync(await UploadCoverAsync(owner, game, Png))).GetProperty("coverUrl").GetString();

        var responses = new[]
        {
            await SendAsync(HttpMethod.Put, $"/api/library/{game}/status", other, new { status = "archived" }),
            await SendAsync(HttpMethod.Put, $"/api/library/{game}/color", other, new { color = "red" }),
            await SendAsync(HttpMethod.Put, $"/api/library/{game}/review", other, new { score = 1 }),
            await SendAsync(HttpMethod.Delete, $"/api/library/{game}/review", other),
            await UploadCoverAsync(other, game, Jpeg),
            await SendAsync(HttpMethod.Get, $"/api{cover}", other),
        };

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
        var stored = await GameAsync(owner, game);
        Assert.Equal("playing", stored.GetProperty("status").GetString());
        Assert.Equal(8, stored.GetProperty("review").GetProperty("score").GetInt32());
        Assert.Equal(cover, stored.GetProperty("coverUrl").GetString());
        Assert.Equal(1, StoredFiles());
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.GetAsync($"/api{cover}", Token)).StatusCode);
    }

    [Theory]
    [InlineData("image/png")]
    [InlineData("image/jpeg")]
    [InlineData("image/webp")]
    public async Task Image_is_served_with_the_type_of_its_bytes(string type)
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        var content = type == "image/png" ? Png : type == "image/jpeg" ? Jpeg : Webp;

        var answer = await OkAsync(await UploadCoverAsync(owner, game, content, "page.html", "text/html"));

        Assert.True(answer.GetProperty("hasOwnCover").GetBoolean());
        var url = answer.GetProperty("coverUrl").GetString()!;
        Assert.StartsWith($"/library/{game}/cover/", url);
        var served = await SendAsync(HttpMethod.Get, $"/api{url}", owner);
        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal(type, served.Content.Headers.ContentType!.MediaType);
        Assert.Equal("nosniff", Assert.Single(served.Headers.GetValues("X-Content-Type-Options")));
        var cache = served.Headers.CacheControl!;
        Assert.True(cache.Private);
        Assert.Equal(TimeSpan.FromDays(365), cache.MaxAge);
        Assert.Contains(cache.Extensions, item => item.Name == "immutable");
        Assert.Equal(content, await served.Content.ReadAsByteArrayAsync(Token));
    }

    [Theory]
    [InlineData("", "cover_empty")]
    [InlineData("3C73766720786D6C6E733D22687474703A2F2F7777772E77332E6F72672F323030302F737667222F3E", "cover_type")]
    [InlineData("3C21444F43545950452068746D6C3E3C7363726970743E3C2F7363726970743E", "cover_type")]
    [InlineData("89504E47", "cover_type")]
    [InlineData("FFD8", "cover_type")]
    [InlineData("524946460000000057415645", "cover_type")]
    [InlineData("474946383961", "cover_type")]
    public async Task Files_that_are_not_accepted_images_are_refused(string hex, string code)
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var response = await UploadCoverAsync(owner, game, Convert.FromHexString(hex), "photo.png", "image/png");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await ReadAsync(response)).GetProperty("code").GetString());
        Assert.Equal(0, StoredFiles());
        Assert.False((await GameAsync(owner, game)).GetProperty("hasOwnCover").GetBoolean());
    }

    [Fact]
    public async Task Image_over_5_MB_is_refused()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await OkAsync(await UploadCoverAsync(owner, game, OfSize(MaxCoverBytes)));

        var response = await UploadCoverAsync(owner, game, OfSize(MaxCoverBytes + 1));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("cover_too_large", (await ReadAsync(response)).GetProperty("code").GetString());
        Assert.Equal(1, StoredFiles());
    }

    [Fact]
    public async Task Replacing_the_image_deletes_the_old_file_and_address()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        var old = (await OkAsync(await UploadCoverAsync(owner, game, Png))).GetProperty("coverUrl").GetString();

        var next = (await OkAsync(await UploadCoverAsync(owner, game, Jpeg))).GetProperty("coverUrl").GetString();

        Assert.NotEqual(old, next);
        Assert.Equal(1, StoredFiles());
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/api{old}", owner)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/api{next}", owner)).StatusCode);
    }

    [Fact]
    public async Task Removing_the_game_deletes_the_image()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await OkAsync(await UploadCoverAsync(owner, game, Png));

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/api/library/{game}", owner)).StatusCode);

        Assert.Equal(0, StoredFiles());
    }

    [Fact]
    public async Task Anonymizing_the_account_deletes_the_image()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await OkAsync(await UploadCoverAsync(owner, game, Png));
        var now = DateTime.UtcNow;
        await using var context = CreateContext();
        await context.Users.Where(user => user.Id == owner.Id).ExecuteUpdateAsync(set => set
            .SetProperty(user => user.isActive, false).SetProperty(user => user.DeactivatedAt, now.AddDays(-31)), Token);
        using var scope = Services.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IAccountAnonymizer>().AnonymizeExpiredAccountsAsync(now, Token);

        Assert.Equal(0, StoredFiles());
        Assert.False(await context.LibraryEntries.AnyAsync(entry => entry.UserId == owner.Id, Token));
    }

    [Fact]
    public async Task Saves_and_images_share_the_quota()
    {
        var (owner, _) = await SeedUsersAsync();
        var first = await CreateGameAsync(owner, "First");
        var second = await CreateGameAsync(owner, "Second");
        await SetQuotaAsync(owner, 1000);
        await OkAsync(await UploadCoverAsync(owner, first, OfSize(600)));

        var save = await UploadSaveAsync(owner, second, 401);
        Assert.Equal(HttpStatusCode.Conflict, save.StatusCode);
        Assert.Equal("storage_full", (await ReadAsync(save)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.Created, (await UploadSaveAsync(owner, second, 400)).StatusCode);

        var image = await UploadCoverAsync(owner, second, OfSize(12));
        Assert.Equal(HttpStatusCode.Conflict, image.StatusCode);
        Assert.Equal("storage_full", (await ReadAsync(image)).GetProperty("code").GetString());
        Assert.Equal(2, StoredFiles());
        // The image that goes away no longer counts.
        await OkAsync(await UploadCoverAsync(owner, first, OfSize(600)));

        var storage = await OkAsync(await SendAsync(HttpMethod.Get, "/api/library/storage", owner));
        Assert.Equal(1000, storage.GetProperty("usedBytes").GetInt64());
        Assert.Equal(
            [("First", 600L), ("Second", 400L)],
            storage.GetProperty("games").EnumerateArray().Select(item => (item.GetProperty("title").GetString()!, item.GetProperty("bytes").GetInt64())));
    }

    [Fact]
    public async Task Simultaneous_images_cannot_pass_the_quota()
    {
        var (owner, _) = await SeedUsersAsync();
        var games = new[] { await CreateGameAsync(owner, "A"), await CreateGameAsync(owner, "B"), await CreateGameAsync(owner, "C"), await CreateGameAsync(owner, "D") };
        await SetQuotaAsync(owner, 250);

        var responses = await Task.WhenAll(games.Select(game => UploadCoverAsync(owner, game, OfSize(100))));

        Assert.Equal(2, responses.Count(response => response.StatusCode == HttpStatusCode.OK));
        Assert.Equal(2, StoredFiles());
    }

    [Fact]
    public async Task Too_many_images_are_limited_for_each_user()
    {
        var (owner, other) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        var otherGame = await CreateGameAsync(other);
        HttpResponseMessage last = null!;
        for (var count = 0; count < 21; count++)
        {
            last = await UploadCoverAsync(owner, game, []);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
        await OkAsync(await UploadCoverAsync(other, otherGame, Png));
    }

    [Fact]
    public async Task A_game_at_100_percent_counts_as_finished_for_the_medals()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await OkAsync(await SendAsync(HttpMethod.Put, $"/api/library/{game}/status", owner, new { status = "completed" }));

        var medals = await OkAsync(await SendAsync(HttpMethod.Get, "/api/library/medals", owner));

        Assert.Equal(1, medals.EnumerateArray().Single(medal => medal.GetProperty("id").GetString() == "finished").GetProperty("value").GetInt64());
    }

    [Fact]
    public async Task Migration_adds_the_columns_and_goes_back_with_data()
    {
        await using var shared = CreateContext();
        var address = new NpgsqlConnectionStringBuilder(shared.Database.GetConnectionString()) { Database = "review_migration" };
        await using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseNpgsql(address.ConnectionString).Options);
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync("20261222112453_AddAchievementDifficulties", Token);
        var user = CreateUser("migration@example.test", "Migration");
        context.Users.Add(user);
        await context.SaveChangesAsync(Token);
        await context.Database.ExecuteSqlAsync(
            $"""INSERT INTO "LibraryEntries" ("UserId", "Title", "Description", "Genres", "CardColor", "Status", "LastSaveVersion", "CreatedAt", "UpdatedAt") VALUES ({user.Id}, 'Old', '', ARRAY[]::text[], 'Sea', 'Paused', 0, now(), now())""", Token);

        await migrator.MigrateAsync(cancellationToken: Token);
        context.ChangeTracker.Clear();
        Assert.Equal("Old", (await context.LibraryEntries.AsNoTracking().SingleAsync(Token)).Title);
        await context.Database.ExecuteSqlAsync($"""UPDATE "LibraryEntries" SET "ReviewScore" = 10""", Token);
        await Assert.ThrowsAsync<PostgresException>(() => context.Database.ExecuteSqlAsync($"""UPDATE "LibraryEntries" SET "ReviewScore" = 11""", Token));

        await migrator.MigrateAsync("20261222112453_AddAchievementDifficulties", Token);
        await migrator.MigrateAsync(cancellationToken: Token);
        Assert.Equal("Old", (await context.LibraryEntries.AsNoTracking().SingleAsync(Token)).Title);
        await context.Database.EnsureDeletedAsync(Token);
    }

    private static byte[] OfSize(int bytes)
    {
        var content = new byte[bytes];
        Png.AsSpan(0, Math.Min(Png.Length, bytes)).CopyTo(content);
        return content;
    }

    private int StoredFiles() => Directory.Exists(Factory.SavesPath)
        ? Directory.GetFiles(Factory.SavesPath, "*", SearchOption.AllDirectories).Length
        : 0;

    private async Task SetQuotaAsync(User user, long bytes)
    {
        await using var context = CreateContext();
        await context.Users.Where(candidate => candidate.Id == user.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(candidate => candidate.StorageQuotaBytes, bytes), Token);
    }

    private async Task<HttpResponseMessage> UploadCoverAsync(
        User user, int game, byte[] content, string fileName = "cover.png", string contentType = "image/png")
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Put, $"/api/library/{game}/cover", user);
        var part = new ByteArrayContent(content);
        part.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        request.Content = new MultipartFormDataContent { { part, "file", fileName } };
        return await Client.SendAsync(request, Token);
    }

    private async Task<HttpResponseMessage> UploadSaveAsync(User user, int game, int bytes)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(new byte[bytes]), "file", "a.sav" } };
        return await Client.SendAsync(request, Token);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string uri, User user, object? body = null)
    {
        using var request = CreateAuthorizedRequest(method, uri, user);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        return await Client.SendAsync(request, Token);
    }

    private async Task<int> CreateGameAsync(User user, string title = "Minecraft")
    {
        var response = await SendAsync(HttpMethod.Post, "/api/library", user, new { title });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadAsync(response)).GetProperty("id").GetInt32();
    }

    private async Task<JsonElement> GameAsync(User user, int game) =>
        await OkAsync(await SendAsync(HttpMethod.Get, $"/api/library/{game}", user));

    private static async Task<JsonElement> OkAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadAsync(response);
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);
}
