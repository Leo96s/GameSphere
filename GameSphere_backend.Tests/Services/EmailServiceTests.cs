#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Interfaces;
using GameSphere_backend.Models.FrontendModels;
using GameSphere_backend.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace GameSphere_backend.Tests.Services;

/// <summary>Against a server in this process, so nothing leaves the machine.</summary>
public sealed class EmailServiceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // New each time, because sending closes the attachment.
    private static EmailMessage Message => new(
        "owner@example.test", "Subject", "<p>Body</p>", "player@example.test",
        new EmailAttachment("game.sav.gz", "application/gzip", new MemoryStream([1, 2, 3, 4])));

    [Fact]
    public async Task Message_has_reply_to_and_attachment()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var received = ReceiveAsync(server);

        Assert.Equal(EmailDelivery.Sent, await CreateService(server).SendEmailAsync(Message, Token));

        var data = await received;
        Assert.Contains("To: owner@example.test", data);
        Assert.Contains("Reply-To: player@example.test", data);
        Assert.Contains("application/gzip", data);
        Assert.Contains("game.sav.gz", data);
        Assert.Contains(Convert.ToBase64String([1, 2, 3, 4]), data);
    }

    [Fact]
    public async Task Server_that_never_answers_leaves_the_delivery_unconfirmed()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var service = CreateService(server, TimeSpan.FromMilliseconds(500));
        var watch = Stopwatch.StartNew();

        Assert.Equal(EmailDelivery.Unconfirmed, await service.SendEmailAsync(Message, Token));
        Assert.InRange(watch.Elapsed, TimeSpan.Zero, TimeSpan.FromSeconds(10));
    }

    [Fact]
    public async Task Refused_connection_is_a_certain_failure()
    {
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var service = CreateService(server);
        server.Stop();

        Assert.Equal(EmailDelivery.Refused, await service.SendEmailAsync(Message, Token));
    }

    [Fact]
    public async Task Refusal_of_the_server_is_logged_with_its_status_only()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var received = ReceiveAsync(server, afterData: "550 refused player@example.test");
        var logger = new CapturingLogger();

        Assert.Equal(EmailDelivery.Refused, await CreateService(server, logger: logger).SendEmailAsync(Message, Token));

        await received;
        var entry = Assert.Single(logger.Errors);
        Assert.Contains(nameof(SmtpStatusCode.MailboxUnavailable), entry);
        Assert.DoesNotContain("player@example.test", entry);
    }

    [Fact]
    public async Task Connection_lost_after_the_content_leaves_the_delivery_unconfirmed()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var received = ReceiveAsync(server, afterData: null);

        Assert.Equal(EmailDelivery.Unconfirmed, await CreateService(server).SendEmailAsync(Message, Token));
        await received;
    }

    [Fact]
    public async Task Person_who_leaves_is_not_logged_as_an_error()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var logger = new CapturingLogger();
        using var request = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));

        Assert.Equal(EmailDelivery.Unconfirmed, await CreateService(server, logger: logger).SendEmailAsync(Message, request.Token));
        Assert.Empty(logger.Errors);
    }

    [Fact]
    public void Deadline_is_fifty_seconds()
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();

        Assert.Equal(TimeSpan.FromSeconds(50), CreateService(server).SendDeadline);
    }

    private static EmailService CreateService(TcpListener server, TimeSpan? deadline = null, ILogger<EmailService>? logger = null)
    {
        var settings = Options.Create(new EmailSettings
        {
            SmtpServer = "127.0.0.1",
            SmtpPort = ((IPEndPoint)server.LocalEndpoint).Port,
            SenderEmail = "no-reply@example.test",
            SenderName = "GameSphere Tests",
            Username = "test-user",
            Password = "test-email-password",
            EnableSSL = false,
        });
        logger ??= NullLogger<EmailService>.Instance;
        return deadline is { } value
            ? new EmailService(settings, logger) { SendDeadline = value }
            : new EmailService(settings, logger);
    }

    /// <param name="server">The listener.</param>
    /// <param name="afterData">The answer to the content, or null to close the connection without one.</param>
    private static async Task<string> ReceiveAsync(TcpListener server, string? afterData = "250 ok")
    {
        using var client = await server.AcceptTcpClientAsync(Token);
        await using var stream = client.GetStream();
        using var reader = new StreamReader(stream, Encoding.ASCII);
        await using var writer = new StreamWriter(stream, Encoding.ASCII) { AutoFlush = true, NewLine = "\r\n" };
        var data = new List<string>();
        await writer.WriteLineAsync("220 test");
        while (await reader.ReadLineAsync(Token) is { } line)
        {
            if (line == "DATA")
            {
                await writer.WriteLineAsync("354 go on");
                while (await reader.ReadLineAsync(Token) is { } content && content != ".")
                {
                    data.Add(content);
                }

                if (afterData is null)
                {
                    break;
                }

                await writer.WriteLineAsync(afterData);
                continue;
            }

            await writer.WriteLineAsync(line == "QUIT" ? "221 bye" : "250 ok");
            if (line == "QUIT")
            {
                break;
            }
        }

        return string.Join('\n', data);
    }

    private sealed class CapturingLogger : ILogger<EmailService>
    {
        public List<string> Errors { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (logLevel >= LogLevel.Error)
            {
                Errors.Add($"{formatter(state, exception)} {exception}");
            }
        }
    }
}
