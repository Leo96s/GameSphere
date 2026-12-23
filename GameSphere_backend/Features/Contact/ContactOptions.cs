using System.Net.Mail;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Contact;

public sealed class ContactOptions
{
    public const string Section = "Contact";

    /// <summary>Who receives the messages. Empty means the address that sends the emails. Never sent to the site.</summary>
    public string Recipient { get; set; } = string.Empty;
}

public sealed class ContactOptionsValidator : IValidateOptions<ContactOptions>
{
    public ValidateOptionsResult Validate(string? name, ContactOptions options) =>
        string.IsNullOrWhiteSpace(options.Recipient)
        || (MailAddress.TryCreate(options.Recipient, out var address) && address.Address == options.Recipient)
            ? ValidateOptionsResult.Success
            : ValidateOptionsResult.Fail("'Contact:Recipient' must be one email address or empty.");
}
