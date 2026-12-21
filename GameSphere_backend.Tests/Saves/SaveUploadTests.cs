#nullable enable

using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Interfaces;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Saves;

public sealed class SaveUploadTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    private static readonly byte[] Content = Encoding.UTF8.GetBytes("{\"stats\":{}}");

    public SaveUploadTests(PostgreSqlFixture database) : base(database)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Owner_can_upload_list_and_download_a_save()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var upload = await UploadAsync(owner, game, "stats.json", Content);

        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        var save = await ReadAsync(upload);
        Assert.Equal(1, save.GetProperty("version").GetInt32());
        Assert.Equal("stats.json", save.GetProperty("fileName").GetString());
        Assert.Equal(Content.Length, save.GetProperty("sizeBytes").GetInt64());
        Assert.False(save.TryGetProperty("storageKey", out _));
        Assert.Equal(1, (await ReadAsync(await SendAsync(HttpMethod.Get, $"/api/library/{game}/saves", owner))).GetArrayLength());

        var download = await SendAsync(HttpMethod.Get, upload.Headers.Location!.PathAndQuery, owner);

        Assert.Equal(HttpStatusCode.OK, download.StatusCode);
        Assert.Equal(Content, await download.Content.ReadAsByteArrayAsync(Token));
        Assert.Equal("application/octet-stream", download.Content.Headers.ContentType!.MediaType);
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType);
        Assert.Equal("nosniff", Assert.Single(download.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(download.Headers.CacheControl!.NoStore);
    }

    [Fact]
    public async Task Another_users_saves_look_like_they_do_not_exist()
    {
        var (owner, other) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        var ownGame = await CreateGameAsync(other);
        var save = await UploadIdAsync(owner, game);

        var responses = new[]
        {
            await UploadAsync(other, game, "stats.json", Content),
            await SendAsync(HttpMethod.Get, $"/api/library/{game}/saves", other),
            await SendAsync(HttpMethod.Get, $"/api/library/{game}/saves/{save}/content", other),
            await SendAsync(HttpMethod.Get, $"/api/library/{ownGame}/saves/{save}/content", other),
            await SendAsync(HttpMethod.Delete, $"/api/library/{game}/saves/{save}", other),
            await SendAsync(HttpMethod.Delete, $"/api/library/{ownGame}/saves/{save}", other),
            await SendAsync(HttpMethod.Delete, $"/api/library/{game}", other),
        };

        Assert.All(responses, response => Assert.Equal(HttpStatusCode.NotFound, response.StatusCode));
        Assert.Equal(HttpStatusCode.OK, (await SendAsync(HttpMethod.Get, $"/api/library/{game}/saves/{save}/content", owner)).StatusCode);
    }

    [Theory]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("..\\..\\windows\\win.ini", "win.ini")]
    [InlineData("..", "save")]
    [InlineData("a\u0001b.sav", "ab.sav")]
    public async Task Dangerous_file_names_never_reach_the_disk(string name, string shown)
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var upload = await UploadAsync(owner, game, name, Content);

        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Assert.Equal(shown, (await ReadAsync(upload)).GetProperty("fileName").GetString());
        var path = await StoredPathAsync(game);
        Assert.StartsWith(Path.GetFullPath(Factory.SavesPath) + Path.DirectorySeparatorChar, path);
        Assert.True(Guid.TryParseExact(Path.GetFileName(path), "N", out _));
    }

    [Fact]
    public async Task Long_file_name_is_cut_without_splitting_a_character()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var upload = await UploadAsync(owner, game, new string('a', 254) + "\U0001F3AE.sav", Content);

        Assert.Equal(HttpStatusCode.Created, upload.StatusCode);
        Assert.Equal(new string('a', 254), (await ReadAsync(upload)).GetProperty("fileName").GetString());
    }

    [Theory]
    [InlineData("", "save_empty")]
    [InlineData("89504E470D0A1A0A00", "save_type")]
    [InlineData("4D5A9000", "save_type")]
    [InlineData("504B0304", "save_type")]
    [InlineData("25504446", "save_type")]
    public async Task Files_that_are_not_saves_are_rejected_with_a_reason(string hex, string code)
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var response = await UploadAsync(owner, game, "game.sav", Convert.FromHexString(hex));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(code, (await ReadAsync(response)).GetProperty("code").GetString());
        await using var context = CreateContext();
        Assert.False(await context.SaveFiles.AnyAsync(save => save.LibraryEntryId == game, Token));
    }

    [Fact]
    public async Task Save_over_the_limit_is_rejected_and_nothing_is_stored()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        var before = StoredFiles();

        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(owner, game, "fits.sav", new byte[GameSphereApiFactory.MaxSaveBytes])).StatusCode);
        var response = await UploadAsync(owner, game, "big.sav", new byte[GameSphereApiFactory.MaxSaveBytes + 1]);

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Equal("save_too_large", (await ReadAsync(response)).GetProperty("code").GetString());
        Assert.Equal(before + 1, StoredFiles());
    }

    [Fact]
    public async Task Quota_uses_the_account_value_and_counts_every_game()
    {
        var (owner, _) = await SeedUsersAsync();
        var first = await CreateGameAsync(owner, "First");
        var second = await CreateGameAsync(owner, "Second");
        await using var context = CreateContext();
        await SetQuotaAsync(1500);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(owner, first, "a.sav", new byte[1000])).StatusCode);
        var before = StoredFiles();

        var refused = await UploadAsync(owner, second, "b.sav", new byte[501]);

        Assert.Equal(HttpStatusCode.Conflict, refused.StatusCode);
        Assert.Equal("storage_full", (await ReadAsync(refused)).GetProperty("code").GetString());
        Assert.Equal(before, StoredFiles());
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(owner, second, "b.sav", new byte[500])).StatusCode);
        await SetQuotaAsync(3000);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(owner, second, "c.sav", new byte[501])).StatusCode);

        var storage = await ReadAsync(await SendAsync(HttpMethod.Get, "/api/library/storage", owner));
        Assert.Equal(2001, storage.GetProperty("usedBytes").GetInt64());
        Assert.Equal(3000, storage.GetProperty("quotaBytes").GetInt64());
        Assert.Equal(["Second", "First"], storage.GetProperty("games").EnumerateArray().Select(item => item.GetProperty("title").GetString()!));

        Task<int> SetQuotaAsync(long bytes) => context.Users.Where(user => user.Id == owner.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.StorageQuotaBytes, bytes), Token);
    }

    [Fact]
    public async Task Simultaneous_uploads_cannot_pass_the_quota()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await using var context = CreateContext();
        await context.Users.Where(user => user.Id == owner.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.StorageQuotaBytes, 2500L), Token);

        var responses = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => UploadAsync(owner, game, "a.sav", new byte[1000])));

        Assert.Equal(2, responses.Count(response => response.StatusCode == HttpStatusCode.Created));
        Assert.Equal([1, 2], await context.SaveFiles.Where(save => save.LibraryEntryId == game).OrderBy(save => save.Version).Select(save => save.Version).ToListAsync(Token));
    }

    [Fact]
    public async Task Only_the_last_ten_versions_are_kept_and_numbers_are_never_reused()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await UploadAsync(owner, game, "stats.json", Content);
        var oldest = await StoredPathAsync(game);
        for (var count = 0; count < 10; count++)
        {
            Assert.Equal(HttpStatusCode.Created, (await UploadAsync(owner, game, "stats.json", Content)).StatusCode);
        }

        var versions = (await ReadAsync(await SendAsync(HttpMethod.Get, $"/api/library/{game}/saves", owner))).EnumerateArray().ToList();

        Assert.Equal(Enumerable.Range(2, 10).Reverse(), versions.Select(version => version.GetProperty("version").GetInt32()));
        Assert.False(File.Exists(oldest));

        await SendAsync(HttpMethod.Delete, $"/api/library/{game}/saves/{versions[0].GetProperty("id").GetInt32()}", owner);
        Assert.Equal(12, (await ReadAsync(await UploadAsync(owner, game, "stats.json", Content))).GetProperty("version").GetInt32());
    }

    [Fact]
    public async Task Deleting_a_save_removes_its_file()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        var save = await UploadIdAsync(owner, game);
        var path = await StoredPathAsync(game);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/api/library/{game}/saves/{save}", owner)).StatusCode);

        Assert.False(File.Exists(path));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/api/library/{game}/saves/{save}/content", owner)).StatusCode);
    }

    [Fact]
    public async Task Removing_a_game_removes_its_saves_and_hours_and_nothing_else()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner, "Mistake");
        var kept = await CreateGameAsync(owner, "Kept");
        await UploadIdAsync(owner, game);
        await UploadIdAsync(owner, kept);
        await SendAsync(HttpMethod.Put, $"/api/library/{game}/hours", owner, new { minutes = 60 });
        var (path, keptPath) = (await StoredPathAsync(game), await StoredPathAsync(kept));

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(HttpMethod.Delete, $"/api/library/{game}", owner)).StatusCode);

        Assert.False(File.Exists(path));
        Assert.True(File.Exists(keptPath));
        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(HttpMethod.Get, $"/api/library/{game}", owner)).StatusCode);
        await using var context = CreateContext();
        Assert.False(await context.PlayTimeRecords.AnyAsync(record => record.LibraryEntryId == game, Token));
        Assert.False(await context.SaveFiles.AnyAsync(save => save.LibraryEntryId == game, Token));
    }

    [Fact]
    public async Task Save_files_are_deleted_when_an_expired_account_is_anonymized()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await UploadIdAsync(owner, game);
        var path = await StoredPathAsync(game);
        var now = DateTime.UtcNow;
        await using var context = CreateContext();
        await context.Users.Where(user => user.Id == owner.Id).ExecuteUpdateAsync(set => set
            .SetProperty(user => user.isActive, false).SetProperty(user => user.DeactivatedAt, now.AddDays(-31)), Token);
        using var scope = Services.CreateScope();

        await scope.ServiceProvider.GetRequiredService<IAccountAnonymizer>().AnonymizeExpiredAccountsAsync(now, Token);

        Assert.False(File.Exists(path));
        Assert.False(await context.SaveFiles.AnyAsync(save => save.LibraryEntryId == game, Token));
    }

    [Fact]
    public async Task Too_many_uploads_are_limited_for_each_user()
    {
        var (owner, other) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        var otherGame = await CreateGameAsync(other);
        HttpResponseMessage last = null!;
        for (var count = 0; count < 21; count++)
        {
            last = await UploadAsync(owner, game, "empty.sav", []);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, last.StatusCode);
        Assert.NotNull(last.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.Created, (await UploadAsync(other, otherGame, "stats.json", Content)).StatusCode);
    }

    private int StoredFiles() => Directory.Exists(Factory.SavesPath)
        ? Directory.GetFiles(Factory.SavesPath, "*", SearchOption.AllDirectories).Length
        : 0;

    private async Task<string> StoredPathAsync(int game)
    {
        await using var context = CreateContext();
        var key = await context.SaveFiles.Where(save => save.LibraryEntryId == game).OrderByDescending(save => save.Version).Select(save => save.StorageKey).FirstAsync(Token);
        return Assert.Single(Directory.GetFiles(Path.GetFullPath(Factory.SavesPath), key.ToString("N"), SearchOption.AllDirectories));
    }

    private async Task<HttpResponseMessage> UploadAsync(User user, int game, string fileName, byte[] content)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(content), "file", fileName } };
        return await Client.SendAsync(request, Token);
    }

    private async Task<int> UploadIdAsync(User user, int game)
    {
        var response = await UploadAsync(user, game, "stats.json", Content);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadAsync(response)).GetProperty("id").GetInt32();
    }

    private async Task<int> CreateGameAsync(User user, string title = "Minecraft")
    {
        var response = await SendAsync(HttpMethod.Post, "/api/library", user, new { title });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await ReadAsync(response)).GetProperty("id").GetInt32();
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

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);
}
