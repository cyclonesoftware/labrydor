namespace Labrydor.PluginSdk.Catalog;

/// <summary>
/// Reports which extension capabilities are available on this Agent and which are missing. The catalog
/// answers "is there a provider for X?" — never "is X licensed?" — so it is useful in the public product
/// on its own and cannot become a hook for entitlement enforcement.
/// </summary>
public interface ICapabilityCatalog
{
    /// <summary>Availability for every capability, including those with no provider.</summary>
    IReadOnlyList<CapabilityAvailability> GetAll();

    CapabilityAvailability Describe(LabrydorCapability capability);

    bool IsAvailable(LabrydorCapability capability);

    /// <summary>The capabilities that currently have no registered provider.</summary>
    IReadOnlyList<LabrydorCapability> GetMissing();
}
