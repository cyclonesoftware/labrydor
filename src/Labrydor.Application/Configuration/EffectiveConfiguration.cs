using Labrydor.Domain.Configuration;

namespace Labrydor.Application.Configuration;

/// <summary>
/// The resolved configuration an Agent is operating under, together with its management authority.
/// </summary>
/// <remarks>
/// Today the effective configuration is simply the active local configuration. The shape is designed so
/// a future Enterprise integration can compose it from Enterprise-managed objects, local objects, and
/// audited emergency overrides without changing consumers.
/// </remarks>
public sealed record EffectiveConfiguration(
    ManagementAuthority Authority,
    ConfigurationVersion? Version,
    IReadOnlyList<WatchDefinition> Watches,
    IReadOnlyList<WorkflowDefinition> Workflows)
{
    public bool HasActiveConfiguration => Version is not null;

    /// <summary>
    /// An effective configuration for an Agent that has no active configuration yet.
    /// </summary>
    public static EffectiveConfiguration None(ManagementAuthority authority)
        => new(authority, null, Array.Empty<WatchDefinition>(), Array.Empty<WorkflowDefinition>());
}
