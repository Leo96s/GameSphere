#nullable enable

using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Contact;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace GameSphere_backend.Tests.Contact;

public sealed class ContactTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    private const string Message = "The reader does not open this save.";
    private static readonly byte[] Content = Encoding.UTF8.GetBytes("unknown save content");

    public ContactTests(PostgreSqlFixture database) : base(database)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Valid_message_is_sent_to_the_project_with_the_person_as_reply_to()
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);

        var response = await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = $"  {Message}  " });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var email = Assert.Single(EmailService.Messages);
        Assert.Equal("no-reply@example.test", email.To);
        Assert.Equal(owner.Email, email.ReplyTo);
        Assert.Contains("Minecraft", email.Subject);
        Assert.Contains("Minecraft", email.HtmlBody);
        Assert.Contains("v1", email.HtmlBody);
        Assert.Contains("sem leitor", email.HtmlBody);
        Assert.Contains($"{Content.Length} bytes", email.HtmlBody);
        Assert.Contains(Message, email.HtmlBody);
        Assert.Null(email.Attachment);
    }

    [Theory]
    [InlineData("bug")]
    [InlineData("suggestion")]
    public async Task Other_subjects_need_only_a_message(string subject)
    {
        var (owner, _) = await SeedUsersAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, new { subject, message = Message })).StatusCode);
        Assert.Null(Assert.Single(EmailService.Messages).Attachment);
    }

    [Fact]
    public async Task Allowed_save_is_attached_compressed_and_equal_to_the_original()
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);

        var response = await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = Message, includeSave = true });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var attachment = Assert.Single(EmailService.Messages).Attachment!;
        Assert.Equal("game.sav.gz", attachment.FileName);
        Assert.Equal("application/gzip", attachment.ContentType);
        using var gzip = new GZipStream(new MemoryStream(attachment.Content), CompressionMode.Decompress);
        using var original = new MemoryStream();
        await gzip.CopyToAsync(original, Token);
        Assert.Equal(Content, original.ToArray());
    }

    [Fact]
    public async Task Another_users_game_or_save_sends_nothing()
    {
        var (owner, other) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);
        var (ownGame, _) = await CreateSaveAsync(other);

        await AssertProblemAsync(await SendAsync(other, new { subject = "save", gameId = game, saveId = save, message = Message, includeSave = true }),
            HttpStatusCode.NotFound, "game_not_found");
        await AssertProblemAsync(await SendAsync(other, new { subject = "save", gameId = ownGame, saveId = save, message = Message, includeSave = true }),
            HttpStatusCode.NotFound, "save_not_found");
        await AssertProblemAsync(await SendAsync(other, new { subject = "save", gameId = ownGame, saveId = int.MaxValue, message = Message }),
            HttpStatusCode.NotFound, "save_not_found");

        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task Html_and_line_breaks_do_not_change_the_email()
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);
        await using var context = CreateContext();
        await context.LibraryEntries.Where(entry => entry.Id == game)
            .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.Title, "<b>Game</b>\r\nBcc: x@example.test"), Token);
        await context.SaveFiles.Where(file => file.Id == save)
            .ExecuteUpdateAsync(set => set.SetProperty(file => file.FileName, "<a>\r\nX: y.sav"), Token);

        var response = await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = "<script>x</script>\r\nsecond line", includeSave = true });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var email = Assert.Single(EmailService.Messages);
        Assert.DoesNotContain(email.Subject, char.IsControl);
        Assert.DoesNotContain("<script>", email.HtmlBody);
        Assert.DoesNotContain("<b>Game", email.HtmlBody);
        Assert.Contains("&lt;script&gt;x&lt;/script&gt;<br>second line", email.HtmlBody);
        Assert.Equal("<a>X: y.sav.gz", email.Attachment!.FileName);
    }

    [Fact]
    public async Task Save_too_large_after_compression_is_not_sent()
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);
        await using var context = CreateContext();
        var key = await context.SaveFiles.Where(file => file.Id == save).Select(file => file.StorageKey).SingleAsync(Token);
        var storage = Services.GetRequiredService<ISaveStorage>();
        storage.Delete(key);
        // Random bytes do not compress.
        await storage.WriteAsync(key, new MemoryStream(RandomNumberGenerator.GetBytes(16 * 1024 * 1024)), Token);

        await AssertProblemAsync(await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = Message, includeSave = true }),
            HttpStatusCode.RequestEntityTooLarge, "contact_save_too_large");
        Assert.Empty(EmailService.Messages);

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = Message })).StatusCode);
        Assert.Null(Assert.Single(EmailService.Messages).Attachment);
    }

    [Fact]
    public async Task Failed_email_answers_an_error()
    {
        var (owner, _) = await SeedUsersAsync();
        EmailService.IsAvailable = false;

        await AssertProblemAsync(await SendAsync(owner, new { subject = "bug", message = Message }),
            HttpStatusCode.ServiceUnavailable, "contact_unavailable");
    }

    [Fact]
    public async Task Fourth_message_in_a_minute_is_limited_for_each_account()
    {
        var (owner, other) = await SeedUsersAsync();
        for (var count = 0; count < 3; count++)
        {
            Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, new { subject = "bug", message = Message })).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await SendAsync(owner, new { subject = "bug", message = Message })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(other, new { subject = "bug", message = Message })).StatusCode);
        Assert.Equal(4, EmailService.Messages.Count);
    }

    [Fact]
    public async Task Daily_limit_counts_only_valid_messages_of_one_account()
    {
        var (owner, other) = await SeedUsersAsync();
        var limit = Services.GetRequiredService<ContactDailyLimit>();
        for (var count = 0; count < 9; count++)
        {
            Assert.True(limit.TryTake(owner.Id));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await SendAsync(owner, new { subject = "save", gameId = int.MaxValue, message = Message })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, new { subject = "bug", message = Message })).StatusCode);
        await AssertProblemAsync(await SendAsync(owner, new { subject = "bug", message = Message }),
            HttpStatusCode.TooManyRequests, "contact_daily_limit");
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(other, new { subject = "bug", message = Message })).StatusCode);
        Assert.Equal(2, EmailService.Messages.Count);
    }

    [Theory]
    [InlineData("""{"message":"A message long enough"}""")]
    [InlineData("""{"subject":"other","message":"A message long enough"}""")]
    [InlineData("""{"subject":"bug"}""")]
    [InlineData("""{"subject":"bug","message":"   short     "}""")]
    [InlineData("""{"subject":"save","message":"A message long enough"}""")]
    [InlineData("""{"subject":"save","gameId":1,"includeSave":true,"message":"A message long enough"}""")]
    [InlineData("""{"subject":"bug","gameId":1,"message":"A message long enough"}""")]
    [InlineData("""{"subject":"suggestion","saveId":1,"message":"A message long enough"}""")]
    [InlineData("""{"subject":"bug","includeSave":true,"message":"A message long enough"}""")]
    public async Task Invalid_requests_are_refused(string body)
    {
        var (owner, _) = await SeedUsersAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await SendJsonAsync(owner, body)).StatusCode);
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task Message_longer_than_the_limit_is_refused()
    {
        var (owner, _) = await SeedUsersAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await SendAsync(owner, new { subject = "bug", message = new string('a', 2001) })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, new { subject = "bug", message = new string('a', 2000) })).StatusCode);
    }

    [Fact]
    public async Task Visitors_cannot_send_messages()
    {
        var response = await Client.PostAsJsonAsync("/api/contact", new { subject = "bug", message = Message }, Token);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public void Daily_limit_frees_a_place_after_a_day()
    {
        var clock = new ManualClock();
        var limit = new ContactDailyLimit(clock);
        for (var count = 0; count < 10; count++)
        {
            Assert.True(limit.TryTake(1));
        }

        clock.Now += TimeSpan.FromHours(23);
        Assert.False(limit.TryTake(1));
        clock.Now += TimeSpan.FromHours(1);
        Assert.True(limit.TryTake(1));
    }

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 23, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private async Task<(int Game, int Save)> CreateSaveAsync(User user)
    {
        using var create = CreateAuthorizedRequest(HttpMethod.Post, "/api/library", user);
        create.Content = JsonContent.Create(new { title = "Minecraft" });
        var game = (await ReadAsync(await Client.SendAsync(create, Token))).GetProperty("id").GetInt32();
        using var upload = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        upload.Content = new MultipartFormDataContent { { new ByteArrayContent(Content), "file", "game.sav" } };
        var response = await Client.SendAsync(upload, Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (game, (await ReadAsync(response)).GetProperty("id").GetInt32());
    }

    private async Task<HttpResponseMessage> SendAsync(User user, object body) => await SendJsonAsync(user, JsonSerializer.Serialize(body));

    private async Task<HttpResponseMessage> SendJsonAsync(User user, string body)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, "/api/contact", user);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return await Client.SendAsync(request, Token);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await ReadAsync(response)).GetProperty("code").GetString());
    }

    private static async Task<JsonElement> ReadAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);
}
