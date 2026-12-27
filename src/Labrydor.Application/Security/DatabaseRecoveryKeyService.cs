namespace Labrydor.Application.Security;

/// <summary>Creates recovery keys for the Agent's database, after checking the administrator's password again.</summary>
public sealed class DatabaseRecoveryKeyService(
    IDatabaseRecoveryKeyStore store, LocalCredentialService credentials, ILocalAuditWriter auditWriter)
{
    public bool Exists => store.Exists;

    /// <summary>Returns the new key, which cannot be shown again, or null when the password is wrong.</summary>
    public async Task<string?> CreateAsync(string actor, string password, CancellationToken cancellationToken)
    {
        LocalPrincipal? principal = await credentials
            .AuthenticateConsolePasswordAsync(actor, password, cancellationToken).ConfigureAwait(false);
        if (principal is null || !LocalAuthorizationPolicy.IsAuthorized(principal.Role, LocalPermission.ManageCredentials))
        {
            return null;
        }

        // Audit first. If that failed after the old key was replaced, nobody would ever see the new one.
        await auditWriter.RecordAsync(
            actor, AuditActions.DatabaseRecoveryKeyCreated, "database", null, null, cancellationToken).ConfigureAwait(false);
        return store.Create();
    }
}
