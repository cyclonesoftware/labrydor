namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>A single email to send. Credentials are resolved from secrets before this is built.</summary>
public sealed record EmailRequest(
    string From,
    string To,
    string Subject,
    string Body,
    string SmtpHost,
    int SmtpPort,
    bool UseSsl,
    string? Username,
    string? Password,
    string? IdempotencyToken = null);

/// <summary>Sends email. Abstracted so the executor can be tested without a live SMTP server.</summary>
public interface IEmailSender
{
    Task SendAsync(EmailRequest request, CancellationToken cancellationToken);
}
