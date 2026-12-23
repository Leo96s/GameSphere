#nullable enable

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Contact;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Interfaces;
using GameSphere_backend.Models.BackendModels;
using GameSphere_backend.Models.FrontendModels;
using GameSphere_backend.Services;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Xunit;

namespace GameSphere_backend.Tests.Contact;

public abstract class ContactTestBase(PostgreSqlFixture database) : UserAccountTestBase(database)
{
    protected const string Text = "The reader does not open this save.";
    protected static readonly byte[] SaveContent = Encoding.UTF8.GetBytes("unknown save content");

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    protected async Task<int> CreateGameAsync(User user, string title = "Minecraft")
    {
        using var create = CreateAuthorizedRequest(HttpMethod.Post, "/api/library", user);
        create.Content = JsonContent.Create(new { title });
        var response = await Client.SendAsync(create, Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetInt32();
    }

    protected async Task<(int Game, int Save)> CreateSaveAsync(User user, string title = "Minecraft")
    {
        var game = await CreateGameAsync(user, title);
        using var upload = CreateAuthorizedRequest(HttpMethod.Post, $"/api/library/{game}/saves", user);
        upload.Content = new MultipartFormDataContent { { new ByteArrayContent(SaveContent), "file", "game.sav" } };
        var response = await Client.SendAsync(upload, Token);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (game, (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("id").GetInt32());
    }

    protected async Task<Guid> KeyOfAsync(int save)
    {
        await using var context = CreateContext();
        return await context.SaveFiles.Where(file => file.Id == save).Select(file => file.StorageKey).SingleAsync(Token);
    }

    protected Task<HttpResponseMessage> SendAsync(User user, object body) => SendJsonAsync(user, JsonSerializer.Serialize(body));

    protected async Task<HttpResponseMessage> SendJsonAsync(User user, string body)
    {
        using var request = CreateAuthorizedRequest(HttpMethod.Post, "/api/contact", user);
        request.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return await Client.SendAsync(request, Token);
    }

    protected static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode status, string code)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.Equal(code, (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("code").GetString());
    }

    protected static byte[] Decompress(byte[] compressed)
    {
        using var gzip = new GZipStream(new MemoryStream(compressed), CompressionMode.Decompress);
        using var original = new MemoryStream();
        gzip.CopyTo(original);
        return original.ToArray();
    }
}

public sealed class ContactEdgeTests(PostgreSqlFixture database) : ContactTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private const int Limit = 15 * 1024 * 1024;

    private async Task ReplaceContentAsync(int save, byte[] content)
    {
        var key = await KeyOfAsync(save);
        var storage = Services.GetRequiredService<ISaveStorage>();
        storage.Delete(key);
        await storage.WriteAsync(key, new MemoryStream(content), Token);
    }

    [Fact]
    public async Task Save_of_another_game_of_the_same_person_is_not_found()
    {
        var (owner, _) = await SeedUsersAsync();
        var (_, save) = await CreateSaveAsync(owner);
        var otherGame = await CreateGameAsync(owner, "Terraria");

        await AssertProblemAsync(await SendAsync(owner, new { subject = "save", gameId = otherGame, saveId = save, message = Text, includeSave = true }),
            HttpStatusCode.NotFound, "save_not_found");
        Assert.Empty(EmailService.Messages);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task Impossible_game_is_not_found(int game)
    {
        var (owner, _) = await SeedUsersAsync();

        await AssertProblemAsync(await SendAsync(owner, new { subject = "save", gameId = game, message = Text }),
            HttpStatusCode.NotFound, "game_not_found");
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task Deactivated_account_sends_nothing()
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);
        await using var context = CreateContext();
        await context.Users.Where(user => user.Id == owner.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(user => user.isActive, false), Token);

        var response = await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = Text, includeSave = true });

        Assert.Contains(response.StatusCode, new[] { HttpStatusCode.Unauthorized, HttpStatusCode.Forbidden });
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task Refused_permission_never_attaches()
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);

        var response = await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = Text, includeSave = false });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await response.Content.ReadAsByteArrayAsync(Token));
        Assert.Null(Assert.Single(EmailService.Messages).Attachment);
    }

    [Theory]
    [InlineData("""{"subject":null,"message":"A message long enough"}""")]
    [InlineData("""{"subject":"bug","message":null}""")]
    [InlineData("""{"subject":"bug","message":"                    "}""")]
    [InlineData("""{"subject":"bug","message":" \r\n\t  \r\n\t  \r\n\t "}""")]
    [InlineData("""{"subject":"bug","message":"   123456789   "}""")]
    public async Task Empty_or_short_messages_are_refused(string body)
    {
        var (owner, _) = await SeedUsersAsync();

        Assert.Equal(HttpStatusCode.BadRequest, (await SendJsonAsync(owner, body)).StatusCode);
        Assert.Empty(EmailService.Messages);
    }

    [Fact]
    public async Task Length_is_measured_without_the_outer_spaces()
    {
        var (owner, _) = await SeedUsersAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(owner, new { subject = "bug", message = "   1234567890   " })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent,
            (await SendAsync(owner, new { subject = "bug", message = $"   {new string('a', 2000)}   " })).StatusCode);
    }

    /// <summary>Content that does not compress, sized so that its gzip has exactly <paramref name="target"/> bytes.</summary>
    private static byte[] ContentWithCompressedSize(int target)
    {
        var random = new byte[target + 1024];
        new Random(1).NextBytes(random);
        var length = target - 8192;
        for (var attempt = 0; attempt < 40; attempt++)
        {
            using var compressed = new MemoryStream();
            using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
            {
                gzip.Write(random, 0, length);
            }

            if (compressed.Length == target)
            {
                return random[..length];
            }

            length += (int)(target - compressed.Length);
        }

        throw new InvalidOperationException("No content with that compressed size.");
    }

    [Theory]
    [InlineData(Limit, true)]
    [InlineData(Limit + 1, false)]
    public async Task Limit_is_exactly_fifteen_megabytes_after_compression(int compressedSize, bool accepted)
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);
        var content = ContentWithCompressedSize(compressedSize);
        await ReplaceContentAsync(save, content);

        var response = await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = Text, includeSave = true });

        if (accepted)
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
            var attachment = Assert.Single(EmailService.Messages).Attachment!;
            Assert.Equal(Limit, attachment.Content.Length);
            Assert.True(content.AsSpan().SequenceEqual(Decompress(attachment.Content)));
        }
        else
        {
            await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, "contact_save_too_large");
            Assert.Empty(EmailService.Messages);
        }
    }

    [Fact]
    public async Task Save_above_fifteen_megabytes_that_compresses_well_is_attached()
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);
        var content = new byte[20 * 1024 * 1024];
        await ReplaceContentAsync(save, content);

        var response = await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = Text, includeSave = true });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(content.AsSpan().SequenceEqual(Decompress(Assert.Single(EmailService.Messages).Attachment!.Content)));
    }

    [Fact]
    public async Task Missing_content_answers_404_without_using_the_daily_limit()
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);
        Services.GetRequiredService<ISaveStorage>().Delete(await KeyOfAsync(save));
        var limit = Services.GetRequiredService<ContactDailyLimit>();
        for (var count = 0; count < 9; count++)
        {
            Assert.True(limit.TryTake(owner.Id));
        }

        await AssertProblemAsync(await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = Text, includeSave = true }),
            HttpStatusCode.NotFound, "save_not_found");
        Assert.Empty(EmailService.Messages);
        Assert.Equal(HttpStatusCode.NoContent,
            (await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = Text })).StatusCode);
    }

    [Fact]
    public async Task Save_too_large_does_not_use_the_daily_limit()
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);
        await ReplaceContentAsync(save, RandomNumberGenerator.GetBytes(16 * 1024 * 1024));
        var limit = Services.GetRequiredService<ContactDailyLimit>();
        for (var count = 0; count < 9; count++)
        {
            Assert.True(limit.TryTake(owner.Id));
        }

        await AssertProblemAsync(await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = Text, includeSave = true }),
            HttpStatusCode.RequestEntityTooLarge, "contact_save_too_large");
        Assert.Equal(HttpStatusCode.NoContent,
            (await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = Text })).StatusCode);
    }

    [Fact]
    public async Task Simultaneous_requests_respect_the_limit_of_each_account()
    {
        var (owner, other) = await SeedUsersAsync();

        var responses = await Task.WhenAll(Enumerable.Range(0, 20)
            .Select(index => SendAsync(index % 2 == 0 ? owner : other, new { subject = "bug", message = Text })));

        Assert.Equal(6, responses.Count(response => response.StatusCode == HttpStatusCode.NoContent));
        Assert.Equal(14, responses.Count(response => response.StatusCode == HttpStatusCode.TooManyRequests));
        // Counted by the answers: the fake email service is not safe for simultaneous writes.
        Assert.All(new[] { 0, 1 }, account => Assert.Equal(3,
            responses.Where((response, index) => index % 2 == account && response.StatusCode == HttpStatusCode.NoContent).Count()));
    }

    [Fact]
    public async Task Simultaneous_requests_cannot_pass_the_daily_limit()
    {
        var (owner, _) = await SeedUsersAsync();
        var limit = Services.GetRequiredService<ContactDailyLimit>();
        for (var count = 0; count < 9; count++)
        {
            Assert.True(limit.TryTake(owner.Id));
        }

        var responses = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => SendAsync(owner, new { subject = "bug", message = Text })));

        Assert.Single(responses, response => response.StatusCode == HttpStatusCode.NoContent);
        Assert.Equal(2, responses.Count(response => response.StatusCode == HttpStatusCode.TooManyRequests));
        Assert.Single(EmailService.Messages);
    }

    [Fact]
    public void Daily_limit_is_exact_under_contention()
    {
        var limit = new ContactDailyLimit(TimeProvider.System);
        var taken = new ConcurrentBag<int>();

        Parallel.For(0, 1000, index =>
        {
            if (limit.TryTake(index % 4))
            {
                taken.Add(index % 4);
            }
        });

        Assert.All(Enumerable.Range(0, 4), account => Assert.Equal(10, taken.Count(id => id == account)));
    }

    [Theory]
    [InlineData("not-an-email")]
    [InlineData("Owner <owner@example.test>")]
    public async Task Invalid_recipient_stops_the_server_at_startup(string recipient)
    {
        await using var factory = new GameSphereApiFactory(database);
        await using var application = factory.WithWebHostBuilder(builder => builder.UseSetting("Contact:Recipient", recipient));

        var error = Assert.ThrowsAny<Exception>(() => application.CreateClient());

        Assert.Contains("Contact:Recipient", error.ToString());
    }
}

/// <summary>The whole way to a mail server inside this process, so nothing leaves the machine.</summary>
public sealed class ContactEmailWireTests(PostgreSqlFixture database) : ContactTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private readonly LoopbackSmtp _smtp = new();
    private readonly CapturingLogs _logs = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        var settings = Options.Create(new EmailSettings
        {
            SmtpServer = "127.0.0.1",
            SmtpPort = _smtp.Port,
            SenderEmail = "no-reply@example.test",
            SenderName = "GameSphere Tests",
            Username = "test-user",
            Password = "test-email-password",
            EnableSSL = false,
        });
        services.AddSingleton<ILoggerProvider>(_logs);
        services.RemoveAll<IEmailService>();
        services.AddSingleton<IEmailService>(provider =>
            new EmailService(settings, provider.GetRequiredService<ILogger<EmailService>>()));
    }

    private async Task HostileNamesAsync(int game, int save, string title, string fileName)
    {
        await using var context = CreateContext();
        await context.LibraryEntries.Where(entry => entry.Id == game)
            .ExecuteUpdateAsync(set => set.SetProperty(entry => entry.Title, title), Token);
        await context.SaveFiles.Where(file => file.Id == save)
            .ExecuteUpdateAsync(set => set.SetProperty(file => file.FileName, fileName), Token);
    }

    [Theory]
    [InlineData("Game\r\nBcc: evil@example.test\r\n\r\n<h1>x</h1>", "a\r\nBcc: evil@example.test\r\n.sav")]
    [InlineData("Ação\u2028Bcc: evil@example.test\u0085X: y \U0001F3AE", "coração\u2029Bcc: evil@example.test \U0001F3AE.sav")]
    [InlineData("   ", "a\"; filename=\"evil.exe\r\nContent-Type: text/html.sav")]
    [InlineData("=?utf-8?B?eA==?=\nTo: evil@example.test", "name\u0001with\u007fcontrols.sav")]
    public async Task Hostile_text_adds_no_header_and_the_attachment_arrives_equal(string title, string fileName)
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);
        await HostileNamesAsync(game, save, title, fileName);
        const string message = "Bcc: evil@example.test\r\n.\r\nMAIL FROM:<evil@example.test>\r\n<img src=x onerror=1>";

        var response = await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message, includeSave = true });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(["no-reply@example.test"], _smtp.Recipients);
        var data = Assert.Single(_smtp.Messages);
        var headers = data.Split("\n\n")[0];
        var names = Regex.Matches(headers, "^([^ \t:][^:]*):", RegexOptions.Multiline).Select(match => match.Groups[1].Value);
        var allowed = new[] { "MIME-Version", "From", "To", "Reply-To", "Date", "Subject", "Content-Type", "Content-Transfer-Encoding" };
        Assert.All(names, name => Assert.Contains(name, allowed));
        Assert.DoesNotContain("<img", data);

        var boundary = Regex.Match(headers, "boundary=\"?([^\";\n]+)").Groups[1].Value;
        var parts = data.Split("--" + boundary).Skip(1).SkipLast(1).Select(part => part.TrimStart('\n')).ToArray();
        Assert.Equal(2, parts.Length);
        var attachment = parts[1].Split("\n\n", 2);
        Assert.StartsWith("Content-Type: application/gzip", attachment[0]);
        Assert.All(attachment[0].Split('\n').Where(line => !line.StartsWith(' ') && !line.StartsWith('\t')),
            line => Assert.Matches("^Content-(Type|Transfer-Encoding|Disposition|ID):", line));
        Assert.Equal(SaveContent, Decompress(Convert.FromBase64String(attachment[1].Replace("\n", ""))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Logs_have_no_personal_data(bool refused)
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);
        await HostileNamesAsync(game, save, "Private-title-marker", "private-file-marker.sav");
        _logs.Entries.Clear();
        _smtp.Refusal = refused ? $"550 refused {owner.Email} private-message-marker" : null;

        var body = new { subject = "save", gameId = game, saveId = save, message = "private-message-marker", includeSave = true };
        var response = await SendAsync(owner, body);
        if (refused)
        {
            await AssertProblemAsync(response, HttpStatusCode.ServiceUnavailable, "contact_unavailable");
            Assert.Contains(_logs.Entries, entry => entry.Contains("Error sending an email"));
        }
        else
        {
            Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        }

        Services.GetRequiredService<ISaveStorage>().Delete(await KeyOfAsync(save));
        await AssertProblemAsync(await SendAsync(owner, body), HttpStatusCode.NotFound, "save_not_found");

        var logs = string.Join('\n', _logs.Entries);
        Assert.Contains("missing from the storage", logs);
        Assert.DoesNotContain("private-message-marker", logs);
        Assert.DoesNotContain("private-file-marker", logs);
        Assert.DoesNotContain("Private-title-marker", logs);
        Assert.DoesNotContain(owner.Email, logs);
        Assert.DoesNotContain("no-reply@example.test", logs);
    }

    private sealed class CapturingLogs : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter) => Entries.Enqueue($"{formatter(state, exception)} {exception}");

        public void Dispose()
        {
        }
    }

    private sealed class LoopbackSmtp
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

        public LoopbackSmtp()
        {
            _listener.Start();
            _ = ListenAsync();
        }

        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

        public string? Refusal { get; set; }

        public List<string> Recipients { get; } = [];

        public List<string> Messages { get; } = [];

        private async Task ListenAsync()
        {
            while (true)
            {
                using var client = await _listener.AcceptTcpClientAsync();
                await using var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII);
                await using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true, NewLine = "\r\n" };
                await writer.WriteLineAsync("220 test");
                while (await reader.ReadLineAsync() is { } line)
                {
                    if (line.StartsWith("RCPT TO:", StringComparison.OrdinalIgnoreCase))
                    {
                        Recipients.Add(line[8..].Trim().Trim('<', '>'));
                    }

                    if (line == "DATA")
                    {
                        await writer.WriteLineAsync("354 go on");
                        var data = new List<string>();
                        while (await reader.ReadLineAsync() is { } content && content != ".")
                        {
                            data.Add(content.StartsWith('.') ? content[1..] : content);
                        }

                        Messages.Add(string.Join('\n', data));
                        await writer.WriteLineAsync(Refusal ?? "250 ok");
                        continue;
                    }

                    await writer.WriteLineAsync(line == "QUIT" ? "221 bye" : "250 ok");
                    if (line == "QUIT")
                    {
                        break;
                    }
                }
            }
        }
    }
}
