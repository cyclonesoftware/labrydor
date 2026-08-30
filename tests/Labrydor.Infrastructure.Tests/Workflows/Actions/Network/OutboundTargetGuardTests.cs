using System.Net;
using Labrydor.Infrastructure.Workflows.Actions.Network;

namespace Labrydor.Infrastructure.Tests.Workflows.Actions.Network;

public sealed class OutboundTargetGuardTests
{
    [Theory]
    [InlineData("127.0.0.1", true)]
    [InlineData("10.0.0.5", true)]
    [InlineData("172.16.4.4", true)]
    [InlineData("192.168.1.10", true)]
    [InlineData("169.254.169.254", true)]
    [InlineData("::1", true)]
    [InlineData("fe80::1", true)]
    [InlineData("fd00::1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("93.184.216.34", false)]
    public void ClassifiesNonPublicAddresses(string ip, bool expectedNonPublic)
    {
        Assert.Equal(expectedNonPublic, OutboundTargetGuard.IsNonPublic(IPAddress.Parse(ip)));
    }

    [Fact]
    public void BlocksPrivateTargetsUnlessAllowed()
    {
        IReadOnlyList<IPAddress> privateAddress = new[] { IPAddress.Parse("10.1.2.3") };

        Assert.NotNull(OutboundTargetGuard.Validate(privateAddress, allowPrivateNetwork: false));
        Assert.Null(OutboundTargetGuard.Validate(privateAddress, allowPrivateNetwork: true));
    }

    [Fact]
    public void AllowsPublicTargets()
    {
        Assert.Null(OutboundTargetGuard.Validate(new[] { IPAddress.Parse("8.8.8.8") }, allowPrivateNetwork: false));
    }
}
