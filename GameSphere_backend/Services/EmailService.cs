using System.Net;
using System.Net.Mail;
using System.Net.Sockets;
using System.Security.Authentication;
using GameSphere_backend.Interfaces;
using GameSphere_backend.Models.FrontendModels;
using Microsoft.Extensions.Options;

namespace GameSphere_backend.Services
{
    /// <summary>
    /// Service responsible for sending emails using SMTP protocol.
    /// </summary>
    /// <remarks>
    /// This service implements the IEmailService interface and provides functionality
    /// for sending HTML emails to users. It uses configuration from EmailSettings
    /// to connect to the SMTP server.
    /// </remarks>
    public class EmailService : IEmailService
    {
        private readonly EmailSettings _emailSettings;
        private readonly ILogger<EmailService> _logger;

        /// <summary>How long an email with attachment can take. <see cref="SmtpClient.Timeout"/> does not apply to asynchronous sends.</summary>
        public TimeSpan SendDeadline { get; init; } = TimeSpan.FromSeconds(50);

        /// <summary>
        /// Initializes a new instance of the EmailService class.
        /// </summary>
        /// <param name="emailSettings">The email configuration options.</param>
        /// <param name="logger">The logger for delivery failures.</param>
        /// <exception cref="ArgumentNullException">Thrown when emailSettings is null.</exception>
        public EmailService(IOptions<EmailSettings> emailSettings, ILogger<EmailService> logger)
        {
            _emailSettings = emailSettings.Value;
            _logger = logger;
        }

        /// <summary>
        /// Sends an email to the specified recipient.
        /// </summary>
        /// <param name="to">The recipient's email address.</param>
        /// <param name="subject">The subject of the email.</param>
        /// <param name="body">The HTML content of the email.</param>
        /// <returns>
        /// A task that represents the asynchronous operation. The task result contains:
        /// <c>true</c> if the email was sent successfully; otherwise, <c>false</c>.
        /// </returns>
        /// <remarks>
        /// This method configures and sends an email using the following settings from EmailSettings:
        /// - SMTP server address
        /// - SMTP port number
        /// - Sender credentials (username and password)
        /// - SSL/TLS configuration
        /// - Sender email address
        /// 
        /// All emails are sent as HTML format.
        /// </remarks>
        public async Task<bool> SendEmailAsync(string to, string subject, string body)
        {
            try
            {
                using var smtpClient = new SmtpClient(_emailSettings.SmtpServer)
                {
                    Port = _emailSettings.SmtpPort,
                    Credentials = new NetworkCredential(_emailSettings.Username, _emailSettings.Password),
                    EnableSsl = _emailSettings.EnableSSL
                };
                
                smtpClient.EnableSsl = _emailSettings.EnableSSL;
                smtpClient.DeliveryMethod = SmtpDeliveryMethod.Network;
                smtpClient.Timeout = 10000; // 10 segundos

                var mailMessage = new MailMessage
                {
                    From = new MailAddress(_emailSettings.SenderEmail),
                    Subject = subject,
                    Body = body,
                    IsBodyHtml = true
                };

                mailMessage.To.Add(to);

                await smtpClient.SendMailAsync(mailMessage);
                return true;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending an email.");
                return false;
            }
        }

        /// <inheritdoc />
        public async Task<EmailDelivery> SendEmailAsync(EmailMessage message, CancellationToken cancellationToken)
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(SendDeadline);
            try
            {
                using var smtpClient = new SmtpClient(_emailSettings.SmtpServer, _emailSettings.SmtpPort)
                {
                    Credentials = new NetworkCredential(_emailSettings.Username, _emailSettings.Password),
                    EnableSsl = _emailSettings.EnableSSL,
                };
                using var mailMessage = new MailMessage
                {
                    From = new MailAddress(_emailSettings.SenderEmail),
                    Subject = message.Subject,
                    Body = message.HtmlBody,
                    IsBodyHtml = true,
                };
                mailMessage.To.Add(message.To);
                mailMessage.ReplyToList.Add(new MailAddress(message.ReplyTo));
                if (message.Attachment is { } file)
                {
                    file.Data.Position = 0;
                    mailMessage.Attachments.Add(new Attachment(file.Data, file.FileName, file.ContentType));
                }

                await smtpClient.SendMailAsync(mailMessage, deadline.Token).WaitAsync(deadline.Token);
                return EmailDelivery.Sent;
            }
            catch (Exception) when (cancellationToken.IsCancellationRequested)
            {
                // The person left the page, so nothing is wrong with the server.
                return EmailDelivery.Unconfirmed;
            }
            catch (Exception ex)
            {
                // Only the type and the status: the message of an SMTP error can have an address.
                _logger.LogError("Error sending an email: {Error} {StatusCode}.", ex.GetType().Name, (ex as SmtpException)?.StatusCode);
                return !deadline.IsCancellationRequested && IsRefusal(ex) ? EmailDelivery.Refused : EmailDelivery.Unconfirmed;
            }
        }

        /// <summary>True when the server answered with a refusal or was never reached.</summary>
        private static bool IsRefusal(Exception exception)
        {
            if (exception is SmtpException { StatusCode: not SmtpStatusCode.GeneralFailure })
            {
                return true;
            }

            for (var cause = exception; cause is not null; cause = cause.InnerException)
            {
                if (cause is FormatException or AuthenticationException or SocketException
                    {
                        SocketErrorCode: SocketError.ConnectionRefused or SocketError.HostNotFound or SocketError.HostUnreachable
                            or SocketError.NetworkUnreachable or SocketError.NoData or SocketError.TryAgain,
                    })
                {
                    return true;
                }
            }

            return false;
        }
    }
}
