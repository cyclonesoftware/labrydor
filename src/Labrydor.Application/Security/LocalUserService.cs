namespace Labrydor.Application.Security;

/// <summary>A user could not be added or changed. The message is written for the person who tried.</summary>
public sealed class LocalUserException(string message) : Exception(message);

/// <summary>
/// Manages the people who can sign in to the console. Administrators cannot remove or demote themselves, so there is
/// always one left.
/// </summary>
public sealed class LocalUserService(ILocalCredentialStore store, LocalCredentialService credentials, ILocalAuditWriter auditWriter) : IDisposable
{
    public const int MinimumPasswordLength = 12;
    public const int MaximumNameLength = 64;

    // One change at a time, so that two administrators cannot remove each other.
    private readonly SemaphoreSlim _changes = new(1, 1);

    public async Task<IReadOnlyList<LocalCredential>> ListAsync(CancellationToken cancellationToken)
        => [.. (await store.GetAllAsync(cancellationToken).ConfigureAwait(false))
            .Where(credential => credential.Kind == LocalCredentialKind.ConsolePassword)];

    public Task AddAsync(string name, LocalRole role, string password, string actor, CancellationToken cancellationToken)
        => ChangeAsync(actor, async () =>
        {
            name = name?.Trim() ?? string.Empty;
            if (name.Length is 0 or > MaximumNameLength || name.Any(char.IsControl))
            {
                throw new LocalUserException($"Enter a user name of up to {MaximumNameLength} characters.");
            }

            // Tokens count too: removing this user would also remove an API token with the same name.
            if ((await store.GetAllAsync(cancellationToken).ConfigureAwait(false))
                .Any(existing => string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase)))
            {
                throw new LocalUserException($"The name '{name}' is already used by a user or API token.");
            }

            CheckRole(role);
            CheckPassword(password);
            await credentials.SetConsolePasswordAsync(name, password, role, actor, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);

    /// <summary>Sets another user's password, which signs them out.</summary>
    public Task ResetPasswordAsync(string name, string password, string actor, CancellationToken cancellationToken)
        => ChangeAsync(actor, async () =>
        {
            LocalCredential user = await GetOtherAsync(name, actor, cancellationToken).ConfigureAwait(false);
            CheckPassword(password);
            await credentials.SetConsolePasswordAsync(user.Name, password, user.Role, actor, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);

    /// <summary>Gives another user a different role, which signs them out.</summary>
    public Task ChangeRoleAsync(string name, LocalRole role, string actor, CancellationToken cancellationToken)
        => ChangeAsync(actor, async () =>
        {
            LocalCredential user = await GetOtherAsync(name, actor, cancellationToken).ConfigureAwait(false);
            CheckRole(role);
            if (role != user.Role)
            {
                await store.UpsertAsync(user with { Role = role }, cancellationToken).ConfigureAwait(false);
                await auditWriter.RecordAsync(
                    actor, AuditActions.CredentialRoleChanged, user.Name, user.Role.ToString(), role.ToString(), cancellationToken)
                    .ConfigureAwait(false);
            }
        }, cancellationToken);

    /// <summary>Removes another user, and any API token with the same name.</summary>
    public Task RemoveAsync(string name, string actor, CancellationToken cancellationToken)
        => ChangeAsync(actor, async () =>
        {
            LocalCredential user = await GetOtherAsync(name, actor, cancellationToken).ConfigureAwait(false);
            await credentials.RemoveAsync(user.Name, actor, cancellationToken).ConfigureAwait(false);
        }, cancellationToken);

    /// <summary>Changes the user's own password and returns a session for it. Their other sessions end.</summary>
    public async Task<LocalConsoleSession> ChangeOwnPasswordAsync(
        string name, string currentPassword, string newPassword, CancellationToken cancellationToken)
    {
        await _changes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            LocalPrincipal user = await credentials
                .AuthenticateConsolePasswordAsync(name, currentPassword, cancellationToken).ConfigureAwait(false)
                ?? throw new LocalUserException("The current password is not right.");
            CheckPassword(newPassword);
            if (newPassword == currentPassword)
            {
                throw new LocalUserException("The new password is the same as the current one.");
            }

            await credentials.SetConsolePasswordAsync(user.Name, newPassword, user.Role, user.Name, cancellationToken).ConfigureAwait(false);
            return await credentials.AuthenticateConsoleSessionAsync(user.Name, newPassword, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("The changed password was not stored.");
        }
        finally
        {
            _changes.Release();
        }
    }

    public void Dispose() => _changes.Dispose();

    private async Task ChangeAsync(string actor, Func<Task> change, CancellationToken cancellationToken)
    {
        await _changes.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            // The request was authorized before it waited here, and another administrator may have changed this one since.
            LocalCredential? administrator = await store
                .GetAsync(actor, LocalCredentialKind.ConsolePassword, cancellationToken).ConfigureAwait(false);
            if (administrator is null || !LocalAuthorizationPolicy.IsAuthorized(administrator.Role, LocalPermission.ManageCredentials))
            {
                throw new LocalUserException("Only an administrator can change users.");
            }

            await change().ConfigureAwait(false);
        }
        finally
        {
            _changes.Release();
        }
    }

    private async Task<LocalCredential> GetOtherAsync(string name, string actor, CancellationToken cancellationToken)
    {
        LocalCredential user = (string.IsNullOrWhiteSpace(name)
            ? null
            : await store.GetAsync(name, LocalCredentialKind.ConsolePassword, cancellationToken).ConfigureAwait(false))
            ?? throw new LocalUserException("That user no longer exists.");
        return user.Name == actor
            ? throw new LocalUserException("You cannot change your own user here. Ask another administrator.")
            : user;
    }

    private static void CheckRole(LocalRole role)
    {
        if (!Enum.IsDefined(role))
        {
            throw new LocalUserException("Choose a role.");
        }
    }

    private static void CheckPassword(string? password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < MinimumPasswordLength)
        {
            throw new LocalUserException($"Use a password of at least {MinimumPasswordLength} characters.");
        }
    }
}
