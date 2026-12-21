#nullable enable

using System;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Xunit;

namespace GameSphere_backend.Tests.Authentication;

public sealed class AccountPrivacyTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    private readonly RecordingLoggerProvider _logs = new();

    public AccountPrivacyTests(PostgreSqlFixture database) : base(database)
    {
    }

    protected override void ConfigureServices(IServiceCollection services) => services.AddSingleton<ILoggerProvider>(_logs);

    [Fact]
    public async Task Failed_notice_of_an_email_change_keeps_the_addresses_out_of_the_logs()
    {
        var (owner, _) = await SeedUsersAsync();
        var newEmail = $"new-{Guid.NewGuid():N}@example.test";
        using var ask = CreateAuthorizedRequest(HttpMethod.Post, $"/api/User/{owner.Id}/email/request", owner);
        ask.Content = JsonContent.Create(new { newEmail, currentPassword = "Test-password-123" });
        await Client.SendAsync(ask, TestContext.Current.CancellationToken);

        EmailService.IsAvailable = false;
        using var confirm = CreateAuthorizedRequest(HttpMethod.Post, $"/api/User/{owner.Id}/email/confirm", owner);
        confirm.Content = JsonContent.Create(new { code = Regex.Match(EmailService.LastBody, "\\b[0-9]{6}\\b").Value });
        var response = await Client.SendAsync(confirm, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(_logs.Messages, message => message.Contains("Email change notification", StringComparison.Ordinal));
        Assert.DoesNotContain(_logs.Messages, message =>
            message.Contains(newEmail, StringComparison.OrdinalIgnoreCase) || message.Contains(owner.Email, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Account_does_not_ask_for_or_return_the_gender()
    {
        var (owner, _) = await SeedUsersAsync();
        using var update = CreateAuthorizedRequest(HttpMethod.Put, $"/api/User/{owner.Id}", owner);
        update.Content = JsonContent.Create(new { firstName = "Ana", lastName = "Silva" });

        var response = await Client.SendAsync(update, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("gender", await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken), StringComparison.OrdinalIgnoreCase);
    }

    private sealed class RecordingLoggerProvider : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Enqueue(formatter(state, exception));

        public void Dispose()
        {
        }
    }
}
