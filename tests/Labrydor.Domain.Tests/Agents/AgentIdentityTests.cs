using Labrydor.Domain.Agents;
using Labrydor.Domain.Common;
using Labrydor.Domain.Nodes;

namespace Labrydor.Domain.Tests.Agents;

public sealed class AgentIdentityTests
{
    [Fact]
    public void CreateGeneratesStableIdentityAndTrimsInstanceName()
    {
        NodeId nodeId = NodeId.New();

        AgentIdentity identity = AgentIdentity.Create(nodeId, "  Agent 01  ");

        Assert.NotEqual(Guid.Empty, identity.Id.Value);
        Assert.Equal(nodeId, identity.NodeId);
        Assert.Equal("Agent 01", identity.InstanceName);
    }

    [Fact]
    public void CreateRejectsBlankInstanceName()
    {
        Assert.Throws<DomainValidationException>(() => AgentIdentity.Create(NodeId.New(), " "));
    }

    [Fact]
    public void RestorePreservesIdentity()
    {
        AgentId id = AgentId.New();
        NodeId nodeId = NodeId.New();

        AgentIdentity identity = AgentIdentity.Restore(id, nodeId, "Agent 01");

        Assert.Equal(id, identity.Id);
        Assert.Equal(nodeId, identity.NodeId);
    }
}
