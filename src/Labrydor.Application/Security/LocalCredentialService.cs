using System.Security.Cryptography;
using System.Text;
using Labrydor.Application.Time;

namespace Labrydor.Application.Security;

/// <summary>
/// Creates and removes local management credentials, generating a strong token for each new credential and
/// auditing the change. The plaintext token is returned exactly once, at creation; only its hash is stored.
/// </summary>
public sealed class LocalCredentialService
{
    private const int TokenBytes = 32;

    private readonly ILocalCredentialStore _credentialStore;
    private readonly ILocalTokenHasher _tokenHasher;
    private readonly ILocalAuditWriter _auditWriter;
    private readonly IClock _clock;

    public LocalCredentialService(
        ILocalCredentialStore credentialStore,
        ILocalTokenHasher tokenHasher,
        ILocalAuditWriter auditWriter,
        IClock clock)
    {
        _credentialStore = credentialStore ?? throw new ArgumentNullException(nameof(credentialStore));
        _tokenHasher = tokenHasher ?? throw new ArgumentNullException(nameof(tokenHasher));
        _auditWriter = auditWriter ?? throw new ArgumentNullException(nameof(auditWriter));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    /// <summary>Creates or rotates a credential and returns its one-time plaintext token.</summary>
    public async Task<string> CreateAsync(string name, LocalRole role, string actor, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        string token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(TokenBytes));
        string salt = _tokenHasher.CreateSalt();
        string hash = _tokenHasher.Hash(token, salt);

        await _credentialStore
            .UpsertAsync(new LocalCredential(name, role, hash, salt, _clock.UtcNow), cancellationToken)
            .ConfigureAwait(false);

        await _auditWriter
            .RecordAsync(actor, AuditActions.CredentialCreated, name, previousValue: null, newValue: role.ToString(), cancellationToken)
            .ConfigureAwait(false);

        return token;
    }

    public async Task SetConsolePasswordAsync(
        string name,
        string password,
        LocalRole role,
        string actor,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        bool exists = await _credentialStore
            .GetAsync(name, LocalCredentialKind.ConsolePassword, cancellationToken)
            .ConfigureAwait(false) is not null;
        string salt = _tokenHasher.CreateSalt();
        string hash = _tokenHasher.Hash(password, salt);

        await _credentialStore
            .UpsertAsync(new LocalCredential(name, role, hash, salt, _clock.UtcNow, LocalCredentialKind.ConsolePassword), cancellationToken)
            .ConfigureAwait(false);

        await _auditWriter
            .RecordAsync(
                actor,
                exists ? AuditActions.CredentialPasswordChanged : AuditActions.CredentialCreated,
                name,
                previousValue: null,
                newValue: $"ConsolePassword:{role}",
                cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<LocalPrincipal?> AuthenticateConsolePasswordAsync(
        string name,
        string password,
        CancellationToken cancellationToken)
        => (await AuthenticateConsoleSessionAsync(name, password, cancellationToken).ConfigureAwait(false))?.Principal;

    public async Task<LocalConsoleSession?> AuthenticateConsoleSessionAsync(
        string name,
        string password,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(password))
        {
            return null;
        }

        LocalCredential? credential = await _credentialStore
            .GetAsync(name, LocalCredentialKind.ConsolePassword, cancellationToken)
            .ConfigureAwait(false);
        if (credential is null)
        {
            return null;
        }

        return _tokenHasher.Verify(password, credential.Salt, credential.TokenHash)
            ? new LocalConsoleSession(new LocalPrincipal(credential.Name, credential.Role), GetConsoleCredentialVersion(credential))
            : null;
    }

    public async Task<bool> IsConsoleSessionValidAsync(
        LocalPrincipal principal,
        string? credentialVersion,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(principal);
        if (string.IsNullOrWhiteSpace(credentialVersion))
        {
            return false;
        }

        LocalCredential? credential = await _credentialStore
            .GetAsync(principal.Name, LocalCredentialKind.ConsolePassword, cancellationToken)
            .ConfigureAwait(false);

        return credential is not null
            && credential.Role == principal.Role
            && string.Equals(GetConsoleCredentialVersion(credential), credentialVersion, StringComparison.Ordinal);
    }

    // Every password set generates a fresh random salt, including same-password rotation and
    // delete/recreate. Derive a revision from it without putting password hashes into cookies.
    private static string GetConsoleCredentialVersion(LocalCredential credential)
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(credential.Salt)));

    public async Task<bool> RemoveAsync(string name, string actor, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(actor);

        bool removed = await _credentialStore.RemoveAsync(name, cancellationToken).ConfigureAwait(false);

        if (removed)
        {
            await _auditWriter
                .RecordAsync(actor, AuditActions.CredentialRemoved, name, previousValue: null, newValue: null, cancellationToken)
                .ConfigureAwait(false);
        }

        return removed;
    }

    public Task<IReadOnlyList<LocalCredential>> ListAsync(CancellationToken cancellationToken)
        => _credentialStore.GetAllAsync(cancellationToken);
}
