namespace Labrydor.PluginSdk.Catalog;

/// <summary>One provider registered against a capability.</summary>
public sealed record CapabilityDescriptor(LabrydorCapability Capability, ProviderMetadata Provider, string? Detail = null);

/// <summary>
/// The availability of a single capability: whether any provider is registered for it and which ones.
/// Availability is purely the presence of a provider — it contains no license or entitlement logic.
/// </summary>
public sealed record CapabilityAvailability(
    LabrydorCapability Capability,
    bool IsAvailable,
    IReadOnlyList<CapabilityDescriptor> Providers);
