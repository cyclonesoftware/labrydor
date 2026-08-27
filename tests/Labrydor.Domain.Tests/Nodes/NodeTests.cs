using Labrydor.Domain.Common;
using Labrydor.Domain.Nodes;

namespace Labrydor.Domain.Tests.Nodes;

public sealed class NodeTests
{
    [Fact]
    public void RegisterTrimsDisplayNameAndStartsUnknown()
    {
        Node node = Node.Register("  Agent 01  ", NodeComponent.LocalAgent);

        Assert.Equal("Agent 01", node.DisplayName);
        Assert.Equal(NodeComponent.LocalAgent, node.Components);
        Assert.Equal(OperationalStatus.Unknown, node.Status);
    }

    [Fact]
    public void RegisterRejectsBlankDisplayName()
    {
        Assert.Throws<DomainValidationException>(() => Node.Register(" ", NodeComponent.LocalAgent));
    }

    [Fact]
    public void RegisterRejectsNodesWithoutLocalComponents()
    {
        Assert.Throws<DomainValidationException>(() => Node.Register("Agent 01", NodeComponent.None));
    }
}
