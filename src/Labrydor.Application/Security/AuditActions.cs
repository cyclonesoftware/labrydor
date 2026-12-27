namespace Labrydor.Application.Security;

/// <summary>Stable audit action identifiers for security- and configuration-sensitive operations.</summary>
public static class AuditActions
{
    public const string SecretSet = "secret.set";
    public const string SecretDeleted = "secret.deleted";
    public const string CredentialCreated = "credential.created";
    public const string CredentialRemoved = "credential.removed";
    public const string CredentialPasswordChanged = "credential.password-changed";
    public const string CredentialRoleChanged = "credential.role-changed";
    public const string DatabaseRecoveryKeyCreated = "database.recovery-key-created";
    public const string DatabaseRecovered = "database.recovered";
    public const string ConfigurationStaged = "configuration.staged";
    public const string ConfigurationActivated = "configuration.activated";
    public const string WatchPaused = "watch.paused";
    public const string WatchResumed = "watch.resumed";
}
