using System.Net.Mail;
using Labrydor.Application.Security;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>
/// Sends an email through the configured SMTP server. The SMTP password is a secret reference resolved at
/// send time and never appears in logs, results, or exceptions (results are redacted). Transport failures
/// are retryable; missing parameters or a missing secret are permanent.
/// </summary>
public sealed class SendEmailActionExecutor : IWorkflowActionExecutor
{
    private readonly ISecretStore _secretStore;
    private readonly IEmailSender _emailSender;

    public SendEmailActionExecutor(ISecretStore secretStore, IEmailSender emailSender)
    {
        _secretStore = secretStore ?? throw new ArgumentNullException(nameof(secretStore));
        _emailSender = emailSender ?? throw new ArgumentNullException(nameof(emailSender));
    }

    public WorkflowActionKind Kind => WorkflowActionKind.SendEmail;

    public async Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken)
    {
        string? from = NetworkActionParameters.Get(context.Action, NetworkActionParameters.From);
        string? to = NetworkActionParameters.Get(context.Action, NetworkActionParameters.To);
        string? host = NetworkActionParameters.Get(context.Action, NetworkActionParameters.SmtpHost);

        if (string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to) || string.IsNullOrWhiteSpace(host))
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.InvalidParameters,
                "'from', 'to', and 'smtpHost' parameters are required.");
        }

        NetworkSecretResolver secrets = new(_secretStore);
        (string? password, string? passwordError) = await secrets
            .ResolveAsync(NetworkActionParameters.Get(context.Action, NetworkActionParameters.SmtpPasswordSecret), treatAsSecret: true, cancellationToken)
            .ConfigureAwait(false);
        if (passwordError is not null)
        {
            return WorkflowActionResult.Permanent(NetworkActionResultCodes.SecretMissing, passwordError);
        }

        SecretRedactor redactor = secrets.CreateRedactor();

        EmailRequest request = new(
            from,
            to,
            NetworkActionParameters.Get(context.Action, NetworkActionParameters.Subject) ?? string.Empty,
            NetworkActionParameters.Get(context.Action, NetworkActionParameters.Body) ?? string.Empty,
            host,
            NetworkActionParameters.GetInt(context.Action, NetworkActionParameters.SmtpPort, 25),
            NetworkActionParameters.GetBool(context.Action, NetworkActionParameters.SmtpUseSsl, true),
            NetworkActionParameters.Get(context.Action, NetworkActionParameters.SmtpUsername),
            password,
            context.AttemptToken);

        try
        {
            await _emailSender.SendAsync(request, cancellationToken).ConfigureAwait(false);
            return WorkflowActionResult.Succeeded(NetworkActionResultCodes.EmailSent, $"Email sent to {to}.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (SmtpException exception)
        {
            return WorkflowActionResult.Retryable(NetworkActionResultCodes.TransportError, redactor.Redact(exception.Message));
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException)
        {
            return WorkflowActionResult.Retryable(NetworkActionResultCodes.TransportError, redactor.Redact(exception.Message));
        }
    }
}
