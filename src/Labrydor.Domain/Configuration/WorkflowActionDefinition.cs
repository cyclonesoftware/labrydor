using Labrydor.Domain.Workflows;

namespace Labrydor.Domain.Configuration;

/// <summary>
/// Configuration-time description of a single Workflow Action.
/// </summary>
/// <remarks>
/// Like <see cref="WatchDefinition"/>, this is a stateless authoring model. It is validated by the
/// Application-layer validators rather than throwing during construction, so a configuration package
/// can be validated as a whole and report every problem it contains.
/// </remarks>
public sealed record WorkflowActionDefinition
{
    public WorkflowActionDefinition(
        WorkflowActionId id,
        int order,
        string name,
        WorkflowActionKind kind,
        IReadOnlyDictionary<string, string>? parameters = null)
    {
        Id = id;
        Order = order;
        Name = name;
        Kind = kind;
        Parameters = parameters ?? EmptyParameters;
    }

    private static readonly IReadOnlyDictionary<string, string> EmptyParameters =
        new Dictionary<string, string>(0);

    public WorkflowActionId Id { get; }

    public int Order { get; }

    public string Name { get; }

    public WorkflowActionKind Kind { get; }

    /// <summary>
    /// Action-specific settings (for example source, destination, and overwrite policy for a filesystem
    /// action). Kept as a neutral string map so the configuration authoring model does not depend on any
    /// specific action implementation.
    /// </summary>
    public IReadOnlyDictionary<string, string> Parameters { get; }
}
