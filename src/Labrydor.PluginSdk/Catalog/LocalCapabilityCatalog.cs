using Labrydor.PluginSdk.Actions;
using Labrydor.PluginSdk.Configuration;
using Labrydor.PluginSdk.Export;
using Labrydor.PluginSdk.Health;
using Labrydor.PluginSdk.Notifications;
using Labrydor.PluginSdk.Secrets;

namespace Labrydor.PluginSdk.Catalog;

/// <summary>
/// Builds a capability catalog from the providers registered on the Agent. Every capability appears in
/// the result even when no provider is registered, so a caller can see exactly what is missing. Host
/// composition (for example dependency injection) supplies the provider collections.
/// </summary>
public sealed class LocalCapabilityCatalog : ICapabilityCatalog
{
    private readonly IReadOnlyDictionary<LabrydorCapability, IReadOnlyList<CapabilityDescriptor>> _byCapability;

    public LocalCapabilityCatalog(
        IEnumerable<IWorkflowActionProvider> actionProviders,
        IEnumerable<INotificationProvider> notificationProviders,
        IEnumerable<ISecretStoreProvider> secretStoreProviders,
        IEnumerable<ILocalConfigurationProvider> configurationProviders,
        IEnumerable<IEventExportSink> eventExportSinks,
        IEnumerable<IHealthContributor> healthContributors)
    {
        ArgumentNullException.ThrowIfNull(actionProviders);
        ArgumentNullException.ThrowIfNull(notificationProviders);
        ArgumentNullException.ThrowIfNull(secretStoreProviders);
        ArgumentNullException.ThrowIfNull(configurationProviders);
        ArgumentNullException.ThrowIfNull(eventExportSinks);
        ArgumentNullException.ThrowIfNull(healthContributors);

        Dictionary<LabrydorCapability, IReadOnlyList<CapabilityDescriptor>> byCapability = new()
        {
            [LabrydorCapability.WorkflowAction] = actionProviders
                .Select(provider => new CapabilityDescriptor(LabrydorCapability.WorkflowAction, provider.Metadata, provider.ActionKind))
                .ToList(),
            [LabrydorCapability.Notification] = Describe(notificationProviders, LabrydorCapability.Notification),
            [LabrydorCapability.SecretStore] = Describe(secretStoreProviders, LabrydorCapability.SecretStore),
            [LabrydorCapability.LocalConfiguration] = Describe(configurationProviders, LabrydorCapability.LocalConfiguration),
            [LabrydorCapability.EventExport] = Describe(eventExportSinks, LabrydorCapability.EventExport),
            [LabrydorCapability.Health] = Describe(healthContributors, LabrydorCapability.Health)
        };

        _byCapability = byCapability;
    }

    public IReadOnlyList<CapabilityAvailability> GetAll()
        => Enum.GetValues<LabrydorCapability>()
            .Select(Describe)
            .ToList();

    public CapabilityAvailability Describe(LabrydorCapability capability)
    {
        IReadOnlyList<CapabilityDescriptor> providers = _byCapability.TryGetValue(capability, out IReadOnlyList<CapabilityDescriptor>? descriptors)
            ? descriptors
            : Array.Empty<CapabilityDescriptor>();

        return new CapabilityAvailability(capability, providers.Count > 0, providers);
    }

    public bool IsAvailable(LabrydorCapability capability) => Describe(capability).IsAvailable;

    public IReadOnlyList<LabrydorCapability> GetMissing()
        => Enum.GetValues<LabrydorCapability>()
            .Where(capability => !IsAvailable(capability))
            .ToList();

    private static IReadOnlyList<CapabilityDescriptor> Describe(
        IEnumerable<ILabrydorProvider> providers,
        LabrydorCapability capability)
        => providers
            .Select(provider => new CapabilityDescriptor(capability, provider.Metadata))
            .ToList();
}
