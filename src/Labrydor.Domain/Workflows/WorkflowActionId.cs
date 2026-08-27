using Labrydor.Domain.Common;

namespace Labrydor.Domain.Workflows;

public readonly record struct WorkflowActionId
{
    public WorkflowActionId(Guid value)
    {
        Value = Guard.NotEmpty(value, nameof(value));
    }

    public Guid Value { get; }

    public static WorkflowActionId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("D");
}
