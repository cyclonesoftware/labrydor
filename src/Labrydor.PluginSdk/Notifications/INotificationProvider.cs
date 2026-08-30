namespace Labrydor.PluginSdk.Notifications;

/// <summary>Severity of a notification, mapped by the provider to its channel's conventions.</summary>
public enum NotificationSeverity
{
    Information = 1,
    Warning = 2,
    Critical = 3
}

/// <summary>An SDK-neutral notification: a target, a subject/body, a severity, and optional properties.</summary>
public sealed record NotificationRequest(
    string Target,
    string Subject,
    string Body,
    NotificationSeverity Severity,
    IReadOnlyDictionary<string, string> Properties);

/// <summary>The result of a delivery attempt.</summary>
public sealed record NotificationOutcome(bool Delivered, string ResultCode, string? Message = null)
{
    public static NotificationOutcome Sent(string resultCode = "Sent") => new(true, resultCode);

    public static NotificationOutcome Failed(string resultCode, string? message = null) => new(false, resultCode, message);
}

/// <summary>A provider that delivers notifications to an external destination.</summary>
public interface INotificationProvider : ILabrydorProvider
{
    Task<NotificationOutcome> SendAsync(NotificationRequest request, CancellationToken cancellationToken);
}
