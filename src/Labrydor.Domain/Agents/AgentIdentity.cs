using Labrydor.Domain.Common;
using Labrydor.Domain.Nodes;

namespace Labrydor.Domain.Agents;

/// <summary>
/// Durable identity of a local Agent runtime, independent of environment-derived values.
/// </summary>
/// <remarks>
/// The identity binds a stable <see cref="AgentId"/> to the <see cref="NodeId"/> of the system
/// hosting the Agent. It intentionally carries no configuration state; the current configuration
/// version and activation history are tracked separately so identity remains stable across
/// configuration changes.
/// </remarks>
public sealed class AgentIdentity
{
    private AgentIdentity(AgentId id, NodeId nodeId, string instanceName)
    {
        Id = id;
        NodeId = nodeId;
        InstanceName = Guard.NotBlank(instanceName, nameof(instanceName));
    }

    public AgentId Id { get; }

    public NodeId NodeId { get; }

    public string InstanceName { get; }

    /// <summary>
    /// Creates a new Agent identity with a freshly generated <see cref="AgentId"/>.
    /// </summary>
    public static AgentIdentity Create(NodeId nodeId, string instanceName)
        => new(AgentId.New(), nodeId, instanceName);

    /// <summary>
    /// Restores a previously persisted Agent identity.
    /// </summary>
    public static AgentIdentity Restore(AgentId id, NodeId nodeId, string instanceName)
        => new(id, nodeId, instanceName);
}
