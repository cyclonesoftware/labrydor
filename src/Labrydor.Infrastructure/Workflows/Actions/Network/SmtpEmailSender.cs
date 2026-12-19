using System.Net;
using System.Net.Mail;

namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>
/// SMTP email sender built on <see cref="SmtpClient"/>. Credentials are used only to authenticate the
/// transport and are never logged.
/// </summary>
public sealed class SmtpEmailSender : IEmailSender
{
    public async Task SendAsync(EmailRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        using MailMessage message = new(request.From, request.To)
        {
            Subject = request.Subject,
            Body = request.Body
        };
        if (!string.IsNullOrWhiteSpace(request.IdempotencyToken))
        {
            message.Headers.Add("X-Labrydor-Idempotency-Key", request.IdempotencyToken);
        }

        using SmtpClient client = new(request.SmtpHost, request.SmtpPort)
        {
            EnableSsl = request.UseSsl
        };

        if (!string.IsNullOrEmpty(request.Username))
        {
            client.Credentials = new NetworkCredential(request.Username, request.Password);
        }

        await client.SendMailAsync(message, cancellationToken).ConfigureAwait(false);
    }
}
