using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Text.Encodings.Web;
using GameSphere_backend.Data;
using GameSphere_backend.Features.Saves;
using GameSphere_backend.Features.Shared;
using GameSphere_backend.Interfaces;
using GameSphere_backend.Models.FrontendModels;
using GameSphere_backend.ServicesResponses;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Features.Contact;

/// <summary>Sends the message of a person to the owner of the site by email. Nothing is stored.</summary>
public sealed class ContactService(
    AppDbContext context,
    ISaveStorage storage,
    IEmailService email,
    ContactDailyLimit dailyLimit,
    ContactAttachmentSlots slots,
    IOptions<ContactOptions> options,
    IOptions<EmailSettings> emailSettings,
    ILogger<ContactService> logger)
{
    /// <summary>Email providers refuse larger messages.</summary>
    private const int MaxAttachmentBytes = 15 * 1024 * 1024;

    public async Task<ServiceResponse<bool>> SendAsync(int userId, ContactRequest request, CancellationToken cancellationToken)
    {
        string? title = null;
        SaveFile? save = null;
        if (request.GameId is { } gameId)
        {
            title = await context.LibraryEntries
                .Where(entry => entry.Id == gameId && entry.UserId == userId)
                .Select(entry => entry.Title)
                .SingleOrDefaultAsync(cancellationToken);
            if (title is null)
            {
                return FeatureResponse.Fail<bool>("NotFound", "game_not_found");
            }

            if (request.SaveId is { } saveId)
            {
                save = await context.SaveFiles.AsNoTracking().SingleOrDefaultAsync(
                    file => file.Id == saveId && file.LibraryEntryId == gameId && file.LibraryEntry!.UserId == userId, cancellationToken);
                if (save is null)
                {
                    return SaveNotFound();
                }
            }
        }

        // Asked before the save is read, and only used when the message is ready.
        if (!dailyLimit.HasLeft(userId))
        {
            return DailyLimitReached();
        }

        if (!request.IncludeSave)
        {
            return await DeliverAsync(userId, request, title, save, null, cancellationToken);
        }

        if (!await slots.Free.WaitAsync(slots.WaitLimit, cancellationToken))
        {
            return FeatureResponse.Fail<bool>("Unavailable", "contact_busy");
        }

        try
        {
            await using var content = storage.OpenRead(save!.StorageKey);
            if (content is null)
            {
                logger.LogError("The content of save {SaveId} is missing from the storage.", save.Id);
                return SaveNotFound();
            }

            if (await CompressAsync(content, cancellationToken) is not { } compressed)
            {
                return FeatureResponse.Fail<bool>("TooLarge", "contact_save_too_large");
            }

            var attachment = new EmailAttachment(SingleLine(save.FileName) + ".gz", "application/gzip", compressed);
            return await DeliverAsync(userId, request, title, save, attachment, cancellationToken);
        }
        finally
        {
            slots.Free.Release();
        }
    }

    private async Task<ServiceResponse<bool>> DeliverAsync(
        int userId, ContactRequest request, string? title, SaveFile? save, EmailAttachment? attachment, CancellationToken cancellationToken)
    {
        var replyTo = await context.Users.Where(user => user.Id == userId).Select(user => user.Email).SingleAsync(cancellationToken);
        if (!dailyLimit.TryTake(userId))
        {
            return DailyLimitReached();
        }

        var label = request.Subject switch
        {
            ContactSubject.Save => "Save que não funciona",
            ContactSubject.Bug => "Erro",
            _ => "Sugestão",
        };
        var message = new EmailMessage(
            string.IsNullOrWhiteSpace(options.Value.Recipient) ? emailSettings.Value.SenderEmail : options.Value.Recipient,
            SingleLine(title is null ? $"GameSphere: {label}" : $"GameSphere: {label} - {title}"),
            Body(label, title, save, request.Message!.Trim()),
            replyTo,
            attachment);

        return await email.SendEmailAsync(message, cancellationToken) switch
        {
            EmailDelivery.Sent => FeatureResponse.Ok(true),
            EmailDelivery.Refused => FeatureResponse.Fail<bool>("Unavailable", "contact_unavailable"),
            _ => FeatureResponse.Fail<bool>("Unavailable", "contact_unconfirmed"),
        };
    }

    private static string Body(string label, string? title, SaveFile? save, string message)
    {
        var body = new StringBuilder();
        Line("Assunto", label);
        if (title is not null)
        {
            Line("Jogo", title);
        }

        if (save is not null)
        {
            Line("Versão", $"v{save.Version}");
            Line("Leitor", save.ReaderId ?? "sem leitor");
            Line("Tamanho do save", string.Create(CultureInfo.InvariantCulture, $"{save.SizeBytes} bytes"));
        }

        var lines = message.ReplaceLineEndings("\n").Split('\n').Select(HtmlEncoder.Default.Encode);
        body.Append("<p>").AppendJoin("<br>", lines).Append("</p>");
        return body.ToString();

        void Line(string name, string value) =>
            body.Append("<p><strong>").Append(HtmlEncoder.Default.Encode(name)).Append(":</strong> ")
                .Append(HtmlEncoder.Default.Encode(value)).Append("</p>");
    }

    /// <summary>Line breaks would add headers to the email.</summary>
    private static string SingleLine(string text) =>
        new(text.Where(character => !char.IsControl(character) && character is not ('\u2028' or '\u2029')).ToArray());

    /// <returns>The content in gzip, or null when it is still too large for an email.</returns>
    private static async Task<MemoryStream?> CompressAsync(Stream content, CancellationToken cancellationToken)
    {
        var compressed = new MemoryStream();
        await using (var gzip = new GZipStream(compressed, CompressionLevel.Optimal, leaveOpen: true))
        {
            var buffer = new byte[81920];
            int read;
            while (compressed.Length <= MaxAttachmentBytes && (read = await content.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await gzip.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            }
        }

        return compressed.Length > MaxAttachmentBytes ? null : compressed;
    }

    private static ServiceResponse<bool> DailyLimitReached() => FeatureResponse.Fail<bool>("TooMany", "contact_daily_limit");

    private static ServiceResponse<bool> SaveNotFound() => FeatureResponse.Fail<bool>("NotFound", "save_not_found");
}
