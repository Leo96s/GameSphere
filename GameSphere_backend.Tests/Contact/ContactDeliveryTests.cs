#nullable enable

using System;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using GameSphere_backend.Features.Contact;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Interfaces;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Xunit;

namespace GameSphere_backend.Tests.Contact;

public sealed class ContactDeliveryTests(PostgreSqlFixture database) : ContactTestBase(database), IClassFixture<PostgreSqlFixture>
{
    private readonly HoldingEmailService _email = new();

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.RemoveAll<IEmailService>();
        services.AddSingleton<IEmailService>(_email);
    }

    [Theory]
    [InlineData(EmailDelivery.Unconfirmed, "contact_unconfirmed")]
    [InlineData(EmailDelivery.Refused, "contact_unavailable")]
    public async Task Failure_says_whether_the_message_may_have_left(EmailDelivery delivery, string code)
    {
        var (owner, _) = await SeedUsersAsync();
        _email.Delivery = delivery;

        await AssertProblemAsync(await SendAsync(owner, new { subject = "bug", message = Text }), HttpStatusCode.ServiceUnavailable, code);
    }

    [Fact]
    public async Task Third_simultaneous_attachment_waits_and_gives_up_without_using_the_daily_limit()
    {
        var (owner, other) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);
        var (otherGame, otherSave) = await CreateSaveAsync(other);
        Services.GetRequiredService<ContactAttachmentSlots>().WaitLimit = TimeSpan.FromMilliseconds(200);
        var limit = Services.GetRequiredService<ContactDailyLimit>();
        for (var count = 0; count < 9; count++)
        {
            Assert.True(limit.TryTake(other.Id));
        }

        var body = new { subject = "save", gameId = game, saveId = save, message = Text, includeSave = true };
        var third = new { subject = "save", gameId = otherGame, saveId = otherSave, message = Text, includeSave = true };
        _email.Hold();
        var first = SendAsync(owner, body);
        var second = SendAsync(owner, body);
        await _email.WaitForAsync(2);

        await AssertProblemAsync(await SendAsync(other, third), HttpStatusCode.ServiceUnavailable, "contact_busy");

        _email.Release();
        Assert.Equal(HttpStatusCode.NoContent, (await first).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await second).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await SendAsync(other, third)).StatusCode);
    }

    [Fact]
    public async Task Exhausted_daily_limit_does_not_open_the_save()
    {
        var (owner, _) = await SeedUsersAsync();
        var (game, save) = await CreateSaveAsync(owner);
        // Opening it would answer that the save is not found.
        Services.GetRequiredService<ISaveStorage>().Delete(await KeyOfAsync(save));
        var limit = Services.GetRequiredService<ContactDailyLimit>();
        for (var count = 0; count < 10; count++)
        {
            Assert.True(limit.TryTake(owner.Id));
        }

        await AssertProblemAsync(await SendAsync(owner, new { subject = "save", gameId = game, saveId = save, message = Text, includeSave = true }),
            HttpStatusCode.TooManyRequests, "contact_daily_limit");
    }

    private sealed class HoldingEmailService : IEmailService
    {
        private readonly SemaphoreSlim _arrived = new(0);
        private TaskCompletionSource? _hold;

        public EmailDelivery Delivery { get; set; } = EmailDelivery.Sent;

        public void Hold() => _hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Release() => _hold!.SetResult();

        public async Task WaitForAsync(int count)
        {
            for (var arrived = 0; arrived < count; arrived++)
            {
                Assert.True(await _arrived.WaitAsync(TimeSpan.FromSeconds(30), Token));
            }
        }

        public async Task<EmailDelivery> SendEmailAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            _arrived.Release();
            if (_hold is not null)
            {
                await _hold.Task;
            }

            return Delivery;
        }

        public Task<bool> SendEmailAsync(string to, string subject, string body) => Task.FromResult(true);
    }
}
