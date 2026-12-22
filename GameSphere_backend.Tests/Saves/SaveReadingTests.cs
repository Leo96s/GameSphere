#nullable enable

using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Saves.Readers;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Saves;

public sealed class SaveReadingTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    public SaveReadingTests(PostgreSqlFixture database) : base(database)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Identifying_a_save_names_the_game_and_stores_nothing()
    {
        var (owner, _) = await SeedUsersAsync();

        var response = await UploadAsync(owner, "/api/library/identify-save", SaveSamples.DaveTheDiver);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var reading = await ReadAsync(response);
        Assert.Equal("Dave the Diver", reading.GetProperty("gameTitle").GetString());
        Assert.Equal("dave-the-diver", reading.GetProperty("reader").GetString());
        Assert.Equal(17, reading.GetProperty("metrics").GetProperty("fish").GetInt64());
        await using var context = CreateContext();
        Assert.False(await context.SaveFiles.AnyAsync(save => save.LibraryEntry!.UserId == owner.Id, Token));
        Assert.False(System.IO.Directory.Exists(Factory.SavesPath));
    }

    [Fact]
    public async Task Identifying_a_red_dead_redemption_2_save_names_the_game_by_its_content()
    {
        var (owner, _) = await SeedUsersAsync();

        var reading = await ReadAsync(await UploadAsync(owner, "/api/library/identify-save", SaveSamples.RedDeadRedemption2("The Long Road (87.6%)")));

        Assert.Equal("Red Dead Redemption 2", reading.GetProperty("gameTitle").GetString());
        Assert.Equal("red-dead-redemption-2", reading.GetProperty("reader").GetString());
        Assert.Equal(87, reading.GetProperty("metrics").GetProperty("completion").GetInt64());
    }

    [Fact]
    public async Task Identifying_an_unknown_save_asks_for_the_game()
    {
        var (owner, _) = await SeedUsersAsync();

        var reading = await ReadAsync(await UploadAsync(owner, "/api/library/identify-save", [1, 2, 3, 4]));

        Assert.Equal(JsonValueKind.Null, reading.GetProperty("gameTitle").ValueKind);
        Assert.Equal(JsonValueKind.Null, reading.GetProperty("reader").ValueKind);
        Assert.Empty(reading.GetProperty("metrics").EnumerateObject());
    }

    [Fact]
    public async Task Identifying_has_the_same_rules_as_uploading()
    {
        var (owner, _) = await SeedUsersAsync();

        var empty = await UploadAsync(owner, "/api/library/identify-save", []);
        var program = await UploadAsync(owner, "/api/library/identify-save", "MZ00"u8.ToArray());
        var large = await UploadAsync(owner, "/api/library/identify-save", new byte[GameSphereApiFactory.MaxSaveBytes + 1]);

        Assert.Equal("save_empty", (await ReadAsync(empty)).GetProperty("code").GetString());
        Assert.Equal("save_type", (await ReadAsync(program)).GetProperty("code").GetString());
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, large.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client.PostAsync("/api/library/identify-save", null, Token)).StatusCode);
    }

    [Fact]
    public async Task Uploaded_save_shows_its_progress_and_where_it_came_from()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);

        var upload = await ReadAsync(await UploadAsync(owner, $"/api/library/{game}/saves", SaveSamples.Minecraft));

        Assert.Equal("minecraft", upload.GetProperty("reader").GetString());
        var listed = Assert.Single((await ListAsync(owner, game)).EnumerateArray());
        Assert.Equal("minecraft", listed.GetProperty("reader").GetString());
        Assert.Equal(1508, listed.GetProperty("metrics").GetProperty("mined").GetInt64());
    }

    [Fact]
    public async Task Save_without_a_reader_is_kept_and_read_when_the_reader_exists()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await UploadAsync(owner, $"/api/library/{game}/saves", Encoding.UTF8.GetBytes("unknown format"));
        await UploadAsync(owner, $"/api/library/{game}/saves", SaveSamples.Minecraft);
        Assert.Equal(JsonValueKind.Null, (await ListAsync(owner, game))[1].GetProperty("reader").ValueKind);
        await using var context = CreateContext();
        var saves = context.SaveFiles.Where(save => save.LibraryEntryId == game);

        // The state left by a version of the application that did not have the Minecraft reader.
        await context.SaveMetrics.Where(metric => metric.SaveFile!.LibraryEntryId == game).ExecuteDeleteAsync(Token);
        await saves.ExecuteUpdateAsync(set => set.SetProperty(save => save.ReaderId, (string?)null).SetProperty(save => save.ReadRevision, 0), Token);
        await RereadAsync();

        var list = await ListAsync(owner, game);
        Assert.Equal("minecraft", list[0].GetProperty("reader").GetString());
        Assert.Equal(1508, list[0].GetProperty("metrics").GetProperty("mined").GetInt64());
        Assert.Equal(JsonValueKind.Null, list[1].GetProperty("reader").ValueKind);
        Assert.All(await saves.Select(save => save.ReadRevision).ToListAsync(Token), revision => Assert.Equal(SaveReaderCatalog.Revision, revision));
    }

    [Fact]
    public async Task Reading_again_replaces_old_values_and_survives_a_missing_file()
    {
        var (owner, _) = await SeedUsersAsync();
        var game = await CreateGameAsync(owner);
        await UploadAsync(owner, $"/api/library/{game}/saves", SaveSamples.Minecraft);
        await UploadAsync(owner, $"/api/library/{game}/saves", SaveSamples.Minecraft);
        await using var context = CreateContext();
        var saves = await context.SaveFiles.AsNoTracking().Where(save => save.LibraryEntryId == game).OrderBy(save => save.Version).ToListAsync(Token);
        Services.GetRequiredService<ISaveStorage>().Delete(saves[0].StorageKey);
        await context.SaveMetrics.Where(metric => metric.SaveFileId == saves[1].Id).ExecuteUpdateAsync(set => set.SetProperty(metric => metric.Value, 1), Token);
        await context.SaveFiles.Where(save => save.LibraryEntryId == game).ExecuteUpdateAsync(set => set.SetProperty(save => save.ReadRevision, 0), Token);

        await RereadAsync();

        var list = await ListAsync(owner, game);
        Assert.Equal(1508, list[0].GetProperty("metrics").GetProperty("mined").GetInt64());
        Assert.Equal(1508, list[1].GetProperty("metrics").GetProperty("mined").GetInt64());
    }

    private async Task RereadAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<SaveRereader>().RereadOutdatedAsync(Token);
    }

    private async Task<JsonElement> ListAsync(User user, int game) =>
        await ReadAsync(await Client.SendAsync(CreateAuthorizedRequest(HttpMethod.Get, $"/api/library/{game}/saves", user), Token));

    private async Task<HttpResponseMessage> UploadAsync(User user, string uri, byte[] content)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, uri, user);
        request.Content = new MultipartFormDataContent { { new ByteArrayContent(content), "file", "game.sav" } };
        return await Client.SendAsync(request, Token);
    }

    private async Task<int> CreateGameAsync(User user)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, "/api/library", user);
        request.Content = JsonContent.Create(new { title = "Minecraft" });
        return (await ReadAsync(await Client.SendAsync(request, Token))).GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);
}
