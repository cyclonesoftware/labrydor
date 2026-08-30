namespace Labrydor.Infrastructure.Workflows.Actions.Network;

/// <summary>Stable, auditable result codes for the network-facing action executors.</summary>
public static class NetworkActionResultCodes
{
    public const string InvalidParameters = "InvalidParameters";
    public const string SecretMissing = "SecretMissing";

    public const string InvalidUrl = "InvalidUrl";
    public const string SchemeNotAllowed = "SchemeNotAllowed";
    public const string BlockedTarget = "BlockedTarget";
    public const string DnsFailure = "DnsFailure";
    public const string RedirectNotFollowed = "RedirectNotFollowed";
    public const string TimedOut = "TimedOut";
    public const string TransportError = "TransportError";

    public const string EmailSent = "EmailSent";
    public const string Uploaded = "Uploaded";
    public const string Downloaded = "Downloaded";
    public const string SftpUnavailable = "SftpTransportUnavailable";
    public const string LogWritten = "LogWritten";
    public const string TrapSent = "TrapSent";
    public const string TrapTargetMissing = "TrapTargetMissing";
    public const string TrapSendFailed = "TrapSendFailed";
}
