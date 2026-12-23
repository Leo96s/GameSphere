#nullable enable

using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Threading.Tasks;
using GameSphere_backend.Features.Contact;
using GameSphere_backend.Tests.Authentication;
using GameSphere_backend.Tests.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace GameSphere_backend.Tests.Contact;

public sealed class ContactRecipientTests : UserAccountTestBase, IClassFixture<PostgreSqlFixture>
{
    public ContactRecipientTests(PostgreSqlFixture database) : base(database)
    {
    }

    protected override void ConfigureServices(IServiceCollection services) =>
        services.PostConfigure<ContactOptions>(options => options.Recipient = "owner-inbox@example.test");

    [Fact]
    public async Task Configured_recipient_gets_the_message_and_is_not_returned()
    {
        var (owner, _) = await SeedUsersAsync();
        using var request = CreateAuthorizedRequest(HttpMethod.Post, "/api/contact", owner);
        request.Content = JsonContent.Create(new { subject = "suggestion", message = "A message long enough" });

        var response = await Client.SendAsync(request, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("owner-inbox@example.test", Assert.Single(EmailService.Messages).To);
    }

    [Theory]
    [InlineData("", true)]
    [InlineData("owner@example.test", true)]
    [InlineData("not-an-email", false)]
    [InlineData("a@example.test, b@example.test", false)]
    [InlineData("owner@example.test\r\nBcc: x@example.test", false)]
    public void Recipient_is_checked_when_the_server_starts(string recipient, bool valid) =>
        Assert.Equal(valid, new ContactOptionsValidator().Validate(null, new ContactOptions { Recipient = recipient }).Succeeded);
}
