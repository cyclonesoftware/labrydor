using Labrydor.Domain.Common;

namespace Labrydor.Domain.Workflows;

public sealed class WorkflowAction
{
    private WorkflowAction(WorkflowActionId id, int order, string name, WorkflowActionKind kind)
    {
        Id = id;
        Order = Guard.Positive(order, nameof(order));
        Name = Guard.NotBlank(name, nameof(name));
        Kind = kind;
    }

    public WorkflowActionId Id { get; }

    public int Order { get; }

    public string Name { get; }

    public WorkflowActionKind Kind { get; }

    public static WorkflowAction Create(int order, string name, WorkflowActionKind kind)
        => new(WorkflowActionId.New(), order, name, kind);
}
