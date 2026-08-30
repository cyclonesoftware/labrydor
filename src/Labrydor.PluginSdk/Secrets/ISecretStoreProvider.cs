namespace Labrydor.PluginSdk.Secrets;

/// <summary>
/// A pluggable secret store. Implementations must encrypt or otherwise protect values at rest and must
/// never return values from <see cref="ListNamesAsync"/> — only <see cref="GetAsync"/> returns a value,
/// and only to the caller that needs it.
/// </summary>
public interface ISecretStoreProvider : ILabrydorProvider
{
    Task<string?> GetAsync(string name, CancellationToken cancellationToken);

    Task SetAsync(string name, string value, CancellationToken cancellationToken);

    Task<bool> DeleteAsync(string name, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> ListNamesAsync(CancellationToken cancellationToken);
}
