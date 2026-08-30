namespace Labrydor.PluginSdk.Configuration;

/// <summary>
/// A point-in-time view of the configuration an Agent should run, expressed as an opaque, versioned
/// document. The SDK keeps configuration as a serialized payload plus a version so a provider is not
/// coupled to Labrydor's internal configuration model; the host validates and interprets it.
/// </summary>
public sealed record ConfigurationSnapshot(long Version, string Format, string Payload);

/// <summary>
/// A provider that supplies local configuration. A future Enterprise Controller composes the same
/// contract to deliver centrally-managed desired state; the local implementation reads it from local
/// storage. Returns <see langword="null"/> when no configuration is available yet.
/// </summary>
public interface ILocalConfigurationProvider : ILabrydorProvider
{
    Task<ConfigurationSnapshot?> GetActiveConfigurationAsync(CancellationToken cancellationToken);
}
