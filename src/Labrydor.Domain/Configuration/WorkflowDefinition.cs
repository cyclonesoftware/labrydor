using Labrydor.Domain.Workflows;

namespace Labrydor.Domain.Configuration;

/// <summary>
/// Configuration-time description of a Workflow, as it appears inside a configuration package.
/// </summary>
/// <remarks>
/// This is distinct from the runtime <see cref="Workflow"/> aggregate. A definition is an immutable,
/// stateless authoring model owned by either the Local Controller or a future Enterprise Controller.
/// Structural and semantic validation is performed by the Application-layer validators.
/// </remarks>
public sealed record WorkflowDefinition
{
    public WorkflowDefinition(
        WorkflowId id,
        string name,
        IReadOnlyList<WorkflowActionDefinition> actions,
        ConfigurationObjectOwnership ownership)
    {
        Id = id;
        Name = name;
        Actions = actions;
        Ownership = ownership;
    }

    public WorkflowId Id { get; }

    public string Name { get; }

    public IReadOnlyList<WorkflowActionDefinition> Actions { get; }

    public ConfigurationObjectOwnership Ownership { get; }
}
