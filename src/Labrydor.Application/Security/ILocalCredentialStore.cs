namespace Labrydor.Application.Security;

/// <summary>Durable storage for local management credentials (name, role, and salted token hash).</summary>
public interface ILocalCredentialStore
{
    Task UpsertAsync(LocalCredential credential, CancellationToken cancellationToken);

    Task<bool> RemoveAsync(string name, CancellationToken cancellationToken);

    Task<LocalCredential?> GetAsync(string name, CancellationToken cancellationToken);

    Task<LocalCredential?> GetAsync(string name, LocalCredentialKind kind, CancellationToken cancellationToken);

    Task<IReadOnlyList<LocalCredential>> GetAllAsync(CancellationToken cancellationToken);
}
