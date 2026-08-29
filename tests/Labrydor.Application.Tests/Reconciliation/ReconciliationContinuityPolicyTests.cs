using Labrydor.Application.Monitoring;
using Labrydor.Application.Reconciliation;

namespace Labrydor.Application.Tests.Reconciliation;

public sealed class ReconciliationContinuityPolicyTests
{
    [Theory]
    [InlineData(MonitorContinuityStatus.Lost, true)]
    [InlineData(MonitorContinuityStatus.Degraded, true)]
    [InlineData(MonitorContinuityStatus.Continuous, false)]
    [InlineData(MonitorContinuityStatus.Unknown, false)]
    public void RequiresReconciliationForGapStatuses(MonitorContinuityStatus status, bool expected)
    {
        Assert.Equal(expected, ReconciliationContinuityPolicy.RequiresReconciliation(status));
    }
}
