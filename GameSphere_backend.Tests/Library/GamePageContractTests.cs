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
using GameSphere_backend.Features.Catalog;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace GameSphere_backend.Tests.Library;

/// <summary>Edge and failure cases of the status, colour, review and own image of a game.</summary>
public sealed class GamePageContractTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    private const int MaxCoverBytes = 5 * 1024 * 1024;

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3];

    public GamePageContractTests(PostgreSqlFixture database) : base(database)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Anonymous_and_inactive_people_reach_no_endpoint(bool inactive)
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await OkAsync(await SendAsync(HttpMethod.Put, $"/api/library/{game}/review", owner, new { score = 8 }));
        var cover = (await OkAsync(await UploadCoverAsync(owner, game, Png))).GetProperty("coverUrl").GetString();
        if (inactive)
        {
            await using var context = CreateContext();
            await context.Users.Where(user => user.Id == owner.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(user => user.isActive, false), Token);
        }

        var calls = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Put, $"/api/library/{game}/status", new { status = "archived" }),
            (HttpMethod.Put, $"/api/library/{game}/color", new { color = "red" }),
            (HttpMethod.Put, $"/api/library/{game}/review", new { score = 1 }),
            (HttpMethod.Delete, $"/api/library/{game}/review", null),
            (HttpMethod.Put, $"/api/library/{game}/cover", null),
            (HttpMethod.Get, $"/api{cover}", null),
        };

        foreach (var (method, path, body) in calls)
        {
            using var request = inactive ? CreateAuthorizedRequest(method, path, owner) : new HttpRequestMessage(method, path);
            if (path.EndsWith("/cover", StringComparison.Ordinal))
            {
                request.Content = new MultipartFormDataContent { { new ByteArrayContent(Jpeg), "file", "a.jpg" } };
            }
            else if (body is not null)
            {
                request.Content = JsonContent.Create(body);
            }

            var status = (await Client.SendAsync(request, Token)).StatusCode;
            Assert.True(status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden, $"{method} {path}: {status}");
        }

        await using var after = CreateContext();
        var entry = await after.LibraryEntries.AsNoTracking().SingleAsync(candidate => candidate.Id == game, Token);
        Assert.Equal(8, entry.ReviewScore);
        Assert.Equal("Playing", entry.Status.ToString());
        Assert.Equal(cover, $"/library/{game}/cover/{entry.CoverKey}");
        Assert.Equal(1, StoredFiles());
    }

    // The contract asks for a whole number; the JSON defaults of the API also read it from text.
    [Fact]
    public async Task A_score_written_as_text_is_read_as_a_number()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var answer = await OkAsync(await SendJsonAsync(owner, $"/api/library/{game}/review", """{"score":"7"}"""));

        Assert.Equal(7, answer.GetProperty("review").GetProperty("score").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendJsonAsync(owner, $"/api/library/{game}/review", """{"score":"7.5"}""")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendJsonAsync(owner, $"/api/library/{game}/review", """{"score":"11"}""")).StatusCode);
    }

    [Fact]
    public async Task A_text_of_spaces_is_an_empty_text()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var answer = await OkAsync(await SendAsync(HttpMethod.Put, $"/api/library/{game}/review", owner, new { score = 3, text = " \n\t " }));

        Assert.Equal("", answer.GetProperty("review").GetProperty("text").GetString());
        await OkAsync(await SendAsync(HttpMethod.Delete, $"/api/library/{game}/review", owner));
        // Deleting what is already gone is not an error.
        await OkAsync(await SendAsync(HttpMethod.Delete, $"/api/library/{game}/review", owner));
    }

    [Fact]
    public async Task No_change_writes_the_details_or_another_part()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await OkAsync(await SendAsync(HttpMethod.Put, $"/api/library/{game}/hours", owner, new { minutes = 600 }));
        await OkAsync(await UploadCoverAsync(owner, game, Png));
        var before = await GameAsync(owner, game);
        var xp = (await OkAsync(await SendAsync(HttpMethod.Get, "/api/library/progress", owner))).GetRawText();
        var extra = new
        {
            status = "archived", color = "red", score = 9, text = "Good",
            title = "Another", description = "x", genres = new[] { "rpg" }, releaseDate = "2000-01-01", catalogId = 1,
        };

        foreach (var part in new[] { "status", "color", "review" })
        {
            await OkAsync(await SendAsync(HttpMethod.Put, $"/api/library/{game}/{part}", owner, extra));
        }

        var after = await GameAsync(owner, game);
        foreach (var name in new[] { "title", "description", "genres", "releaseDate", "catalogId", "coverUrl", "playTime" })
        {
            Assert.Equal(before.GetProperty(name).GetRawText(), after.GetProperty(name).GetRawText());
        }

        Assert.Equal(("archived", "red", 9), (after.GetProperty("status").GetString(), after.GetProperty("cardColor").GetString(), after.GetProperty("review").GetProperty("score").GetInt32()));
        Assert.Equal(xp, (await OkAsync(await SendAsync(HttpMethod.Get, "/api/library/progress", owner))).GetRawText());

        await OkAsync(await SendAsync(HttpMethod.Delete, $"/api/library/{game}/review", owner));
        var deleted = await GameAsync(owner, game);
        Assert.Equal(("archived", "red"), (deleted.GetProperty("status").GetString(), deleted.GetProperty("cardColor").GetString()));
        Assert.True(deleted.GetProperty("hasOwnCover").GetBoolean());
    }

    [Fact]
    public async Task Status_colour_review_and_image_sent_together_are_all_kept()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var responses = await Task.WhenAll(
            UploadCoverAsync(owner, game, Png),
            SendAsync(HttpMethod.Put, $"/api/library/{game}/status", owner, new { status = "paused" }),
            SendAsync(HttpMethod.Put, $"/api/library/{game}/color", owner, new { color = "red" }),
            SendAsync(HttpMethod.Put, $"/api/library/{game}/review", owner, new { score = 6 }));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        var stored = await GameAsync(owner, game);
        Assert.Equal(("paused", "red", 6, true), (
            stored.GetProperty("status").GetString(), stored.GetProperty("cardColor").GetString(),
            stored.GetProperty("review").GetProperty("score").GetInt32(), stored.GetProperty("hasOwnCover").GetBoolean()));
    }

    [Fact]
    public async Task Each_status_filter_gives_only_its_games()
    {
        var (owner, _) = await SeedUsersAsync();
        var statuses = new[] { "backlog", "playing", "paused", "finished", "completed", "abandoned", "archived" };
        foreach (var status in statuses)
        {
            var game = await CreateGameAsync(owner, status);
            await OkAsync(await SendAsync(HttpMethod.Put, $"/api/library/{game}/status", owner, new { status }));
        }

        foreach (var status in statuses)
        {
            var list = await OkAsync(await SendAsync(HttpMethod.Get, $"/api/library?status={status}", owner));
            Assert.Equal(status, Assert.Single(list.GetProperty("items").EnumerateArray()).GetProperty("title").GetString());
        }

        Assert.Equal(7, (await OkAsync(await SendAsync(HttpMethod.Get, "/api/library", owner))).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(HttpMethod.Get, "/api/library?status=done", owner)).StatusCode);
    }

    [Fact]
    public async Task Copies_of_one_game_count_once_as_finished()
    {
        var (owner, _) = await SeedUsersAsync();
        var first = await CreateGameAsync(owner, "First copy");
        var second = await CreateGameAsync(owner, "Second copy");
        await using (var context = CreateContext())
        {
            await context.LibraryEntries.Where(entry => entry.UserId == owner.Id)
                .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.SteamAppId, 367520), Token);
        }

        await OkAsync(await SendAsync(HttpMethod.Put, $"/api/library/{first}/status", owner, new { status = "completed" }));
        await OkAsync(await SendAsync(HttpMethod.Put, $"/api/library/{second}/status", owner, new { status = "finished" }));

        var medals = await OkAsync(await SendAsync(HttpMethod.Get, "/api/library/medals", owner));

        Assert.Equal(1, medals.EnumerateArray().Single(medal => medal.GetProperty("id").GetString() == "finished").GetProperty("value").GetInt64());
    }

    [Theory]
    // PNG signature without its last byte, RIFF with a cut "WEBP", BMP, SVG after a byte order mark, GIF89a.
    [InlineData("89504E470D0A1A")]
    [InlineData("5249464604000000574542")]
    [InlineData("424D3A0000000000")]
    [InlineData("EFBBBF3C7376672F3E")]
    [InlineData("47494638396101000100")]
    public async Task A_cut_or_foreign_signature_is_refused_whatever_the_name(string hex)
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var response = await UploadCoverAsync(owner, game, Convert.FromHexString(hex), "photo.jpg", "image/jpeg");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("cover_type", (await ReadAsync(response)).GetProperty("code").GetString());
        Assert.Equal(0, StoredFiles());
    }

    [Fact]
    public async Task A_request_without_the_file_field_is_refused()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        using var request = CreateAuthorizedRequest(HttpMethod.Put, $"/api/library/{game}/cover", owner);
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(Png), "image", "a.png" } };

        Assert.Equal(HttpStatusCode.BadRequest, (await Client.SendAsync(request, Token)).StatusCode);
        Assert.Equal(0, StoredFiles());
    }

    [Fact]
    public async Task The_key_of_one_game_does_not_open_through_another()
    {
        var (owner, other) = await SeedUsersAsync();
        var first = await CreateGameAsync(owner, "First");
        var second = await CreateGameAsync(owner, "Second");
        var foreign = await CreateGameAsync(other);
        var key = (await OkAsync(await UploadCoverAsync(owner, first, Png))).GetProperty("coverUrl").GetString()!.Split('/')[^1];
        await OkAsync(await UploadCoverAsync(owner, second, Jpeg));
        await OkAsync(await UploadCoverAsync(other, foreign, Jpeg));

        foreach (var (user, path) in new[]
        {
            (owner, $"/api/library/{second}/cover/{key}"),
            (other, $"/api/library/{foreign}/cover/{key}"),
            (owner, $"/api/library/{first}/cover/{Guid.NewGuid()}"),
            (owner, $"/api/library/{first}/cover/not-a-key"),
        })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, path, user)).StatusCode);
        }
    }

    [Fact]
    public async Task The_own_image_wins_over_the_catalogue_also_in_the_list()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await using (var context = CreateContext())
        {
            context.Add(new CatalogGame { Id = 121, CoverImageId = "co1234", RefreshedAt = DateTime.UtcNow });
            await context.SaveChangesAsync(Token);
            await context.LibraryEntries.Where(entry => entry.Id == game)
                .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.CatalogGameId, 121), Token);
        }

        var catalogue = await GameAsync(owner, game);
        Assert.StartsWith("https://images.igdb.com/", catalogue.GetProperty("coverUrl").GetString());
        Assert.False(catalogue.GetProperty("hasOwnCover").GetBoolean());

        var own = (await OkAsync(await UploadCoverAsync(owner, game, Png))).GetProperty("coverUrl").GetString();

        Assert.StartsWith($"/library/{game}/cover/", own);
        var listed = (await OkAsync(await SendAsync(HttpMethod.Get, "/api/library", owner))).GetProperty("items")[0];
        Assert.Equal((own, true), (listed.GetProperty("coverUrl").GetString(), listed.GetProperty("hasOwnCover").GetBoolean()));
        var after = await OkAsync(await SendAsync(HttpMethod.Put, $"/api/library/{game}/status", owner, new { status = "paused" }));
        Assert.Equal(own, after.GetProperty("coverUrl").GetString());
    }

    [Fact]
    public async Task At_a_full_quota_an_image_can_only_be_replaced_by_one_that_fits()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await SetQuotaAsync(owner, 500);
        var url = (await OkAsync(await UploadCoverAsync(owner, game, OfSize(500)))).GetProperty("coverUrl").GetString();

        var larger = await UploadCoverAsync(owner, game, OfSize(501));

        Assert.Equal(HttpStatusCode.Conflict, larger.StatusCode);
        Assert.Equal(url, (await GameAsync(owner, game)).GetProperty("coverUrl").GetString());
        Assert.Equal(1, StoredFiles());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/api{url}", owner)).StatusCode);
        await OkAsync(await UploadCoverAsync(owner, game, OfSize(499)));
        Assert.Equal(1, StoredFiles());
    }

    [Fact]
    public async Task Simultaneous_saves_and_images_cannot_pass_the_quota()
    {
        var (owner, _) = await SeedUsersAsync();
        var first = await CreateGameAsync(owner, "First");
        var second = await CreateGameAsync(owner, "Second");
        await SetQuotaAsync(owner, 250);

        var responses = await Task.WhenAll(
            UploadCoverAsync(owner, first, OfSize(100)), UploadSaveAsync(owner, first, 100),
            UploadCoverAsync(owner, second, OfSize(100)), UploadSaveAsync(owner, second, 100));

        Assert.Equal(2, responses.Count(response => response.IsSuccessStatusCode));
        Assert.Equal(2, responses.Count(response => response.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(2, StoredFiles());
        var storage = await OkAsync(await SendAsync(HttpMethod.Get, "/api/library/storage", owner));
        Assert.Equal(200, storage.GetProperty("usedBytes").GetInt64());
    }

    [Fact]
    public async Task Simultaneous_images_of_one_game_leave_one_file()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => UploadCoverAsync(owner, game, Png)));

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));
        Assert.Equal(1, StoredFiles());
        var url = (await GameAsync(owner, game)).GetProperty("coverUrl").GetString();
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/api{url}", owner)).StatusCode);
    }

    [Fact]
    public async Task A_database_failure_leaves_no_new_file_and_keeps_the_old_one()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        var url = (await OkAsync(await UploadCoverAsync(owner, game, Png))).GetProperty("coverUrl").GetString();
        await using var context = CreateContext();
        await context.Database.ExecuteSqlRawAsync(
            """
            CREATE FUNCTION refuse_cover() RETURNS trigger LANGUAGE plpgsql AS 'BEGIN RAISE EXCEPTION ''refused''; END';
            CREATE TRIGGER refuse_cover BEFORE UPDATE ON "LibraryEntries" FOR EACH ROW EXECUTE FUNCTION refuse_cover();
            """, Token);
        try
        {
            Assert.False(await SucceedsAsync(() => UploadCoverAsync(owner, game, Jpeg)));
        }
        finally
        {
            await context.Database.ExecuteSqlRawAsync("""DROP TRIGGER refuse_cover ON "LibraryEntries"; DROP FUNCTION refuse_cover();""", Token);
        }

        Assert.Equal(1, StoredFiles());
        Assert.Equal(url, (await GameAsync(owner, game)).GetProperty("coverUrl").GetString());
    }

    [Fact]
    public async Task A_storage_that_cannot_write_registers_nothing()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        // A file where the folder should be.
        await File.WriteAllTextAsync(Factory.SavesPath, "x", Token);
        try
        {
            Assert.False(await SucceedsAsync(() => UploadCoverAsync(owner, game, Png)));
        }
        finally
        {
            File.Delete(Factory.SavesPath);
        }

        Assert.False((await GameAsync(owner, game)).GetProperty("hasOwnCover").GetBoolean());
    }

    [Fact]
    public async Task Removing_the_game_deletes_its_image_and_saves_and_keeps_the_others()
    {
        var (owner, _) = await SeedUsersAsync();
        var removed = await CreateGameAsync(owner, "Removed");
        var kept = await CreateGameAsync(owner, "Kept");
        await OkAsync(await UploadCoverAsync(owner, removed, Png));
        Assert.Equal(HttpStatusCode.Created, (await UploadSaveAsync(owner, removed, 10)).StatusCode);
        var url = (await OkAsync(await UploadCoverAsync(owner, kept, Jpeg))).GetProperty("coverUrl").GetString();

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/api/library/{removed}", owner)).StatusCode);

        Assert.Equal(1, StoredFiles());
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/api{url}", owner)).StatusCode);
    }

    private async Task<bool> SucceedsAsync(Func<Task<HttpResponseMessage>> send)
    {
        try
        {
            return (await send()).IsSuccessStatusCode;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Without an exception handler the test server passes the failure on.
            return false;
        }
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

    private async Task<HttpResponseMessage> SendJsonAsync(User user, string uri, string json)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Put, uri, user);
        request.Content = new StringContent(json, Encoding.UTF8, "application/json");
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
