using Labrydor.Application.Monitoring;

namespace Labrydor.Application.Reconciliation;

/// <summary>
/// Decides which monitoring continuity signals require reconciliation. Any continuity status other
/// than <see cref="MonitorContinuityStatus.Continuous"/> means a change may have been missed, so the
/// watch must reconcile before it can be considered healthy again. A later
/// <see cref="MonitorContinuityStatus.Continuous"/> report does not clear the requirement on its own;
/// only a successful reconciliation does.
/// </summary>
public static class ReconciliationContinuityPolicy
{
    public static bool RequiresReconciliation(MonitorContinuityStatus status)
        => status is MonitorContinuityStatus.Degraded or MonitorContinuityStatus.Lost;
}
