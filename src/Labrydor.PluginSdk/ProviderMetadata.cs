namespace Labrydor.PluginSdk;

/// <summary>
/// Identifying metadata every provider exposes. <see cref="Id"/> is a stable, unique identifier (for
/// example <c>com.contoso.actions.teams</c>); <see cref="DisplayName"/> is human-readable; and
/// <see cref="Version"/> is the provider's own version, independent of the SDK version.
/// </summary>
public sealed record ProviderMetadata(string Id, string DisplayName, string? Version = null);

/// <summary>Base contract implemented by every Labrydor extension provider.</summary>
public interface ILabrydorProvider
{
    ProviderMetadata Metadata { get; }
}
