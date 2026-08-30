namespace Labrydor.Application.Security;

/// <summary>
/// Stores local secrets encrypted at rest. Implementations must never return decrypted values through
/// listing or diagnostics — only <see cref="GetAsync"/> returns a value, and only to code that needs it
/// to perform an action. Names are the only thing safe to enumerate.
/// </summary>
public interface ISecretStore
{
    /// <summary>Returns the decrypted secret value, or <see langword="null"/> when no such secret exists.</summary>
    Task<string?> GetAsync(string name, CancellationToken cancellationToken);

    /// <summary>Creates or replaces a secret.</summary>
    Task SetAsync(string name, string value, CancellationToken cancellationToken);

    /// <summary>Deletes a secret. Returns true when a secret was removed.</summary>
    Task<bool> DeleteAsync(string name, CancellationToken cancellationToken);

    /// <summary>Lists the names of stored secrets. Never returns values.</summary>
    Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken);
}
