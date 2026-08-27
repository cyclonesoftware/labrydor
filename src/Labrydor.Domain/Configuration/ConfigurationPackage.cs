namespace Labrydor.Domain.Configuration;

/// <summary>
/// A versioned, self-contained set of configuration definitions for a single Agent.
/// </summary>
/// <remarks>
/// A package is the unit that is validated, staged, and activated as a whole. It is the public shape
/// that both the Local Controller and a future Enterprise Controller use to express desired state.
/// The package is stateless and does not know whether it is currently active; activation state is
/// tracked separately by the configuration source.
/// </remarks>
public sealed record ConfigurationPackage
{
    public ConfigurationPackage(
        ConfigurationVersion version,
        IReadOnlyList<WatchDefinition> watches,
        IReadOnlyList<WorkflowDefinition> workflows)
    {
        Version = version;
        Watches = watches;
        Workflows = workflows;
    }

    public ConfigurationVersion Version { get; }

    public IReadOnlyList<WatchDefinition> Watches { get; }

    public IReadOnlyList<WorkflowDefinition> Workflows { get; }

    /// <summary>
    /// Creates an empty package at the initial version. Useful as an Agent's starting configuration.
    /// </summary>
    public static ConfigurationPackage Empty { get; } = new(
        ConfigurationVersion.Initial,
        Array.Empty<WatchDefinition>(),
        Array.Empty<WorkflowDefinition>());
}
