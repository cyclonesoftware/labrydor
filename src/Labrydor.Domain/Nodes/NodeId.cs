using Labrydor.Domain.Common;

namespace Labrydor.Domain.Nodes;

public readonly record struct NodeId
{
    public NodeId(Guid value)
    {
        Value = Guard.NotEmpty(value, nameof(value));
    }

    public Guid Value { get; }

    public static NodeId New() => new(Guid.NewGuid());

    public override string ToString() => Value.ToString("D");
}
