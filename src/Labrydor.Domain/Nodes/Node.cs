using Labrydor.Domain.Common;

namespace Labrydor.Domain.Nodes;

public sealed class Node
{
    private Node(NodeId id, string displayName, NodeComponent components, OperationalStatus status)
    {
        Id = id;
        DisplayName = Guard.NotBlank(displayName, nameof(displayName));
        Components = ValidateComponents(components);
        Status = status;
    }

    public NodeId Id { get; }

    public string DisplayName { get; }

    public NodeComponent Components { get; }

    public OperationalStatus Status { get; private set; }

    public static Node Register(string displayName, NodeComponent components)
        => new(NodeId.New(), displayName, components, OperationalStatus.Unknown);

    public void MarkStatus(OperationalStatus status)
    {
        Status = status;
    }

    private static NodeComponent ValidateComponents(NodeComponent components)
    {
        if (components == NodeComponent.None)
        {
            throw new DomainValidationException("A node must include at least one local runtime component.");
        }

        return components;
    }
}
