using Labrydor.Domain.Common;

namespace Labrydor.Domain.Workflows;

public readonly record struct WorkflowId
{
    public WorkflowId(Guid value)
    {
        Value = Guard.NotEmpty(value, nameof(value));
    }

    public Guid Value { get; }

    public static WorkflowId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("D");
}
