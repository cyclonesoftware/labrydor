using Labrydor.Application.Monitoring;

namespace Labrydor.Application.Reconciliation;

/// <summary>
/// The continuity reporter that turns a monitoring continuity gap into a durable reconciliation
/// requirement. It replaces <see cref="NoOpMonitorContinuityReporter"/> in the Agent host: when a
/// provider reports a status the <see cref="ReconciliationContinuityPolicy"/> flags, the affected
/// watch is recorded as needing reconciliation before it can be treated as healthy.
/// </summary>
public sealed class ReconciliationMonitorContinuityReporter : IMonitorContinuityReporter
{
    private readonly IWatchReconciliationStateStore _stateStore;

    public ReconciliationMonitorContinuityReporter(IWatchReconciliationStateStore stateStore)
    {
        _stateStore = stateStore ?? throw new ArgumentNullException(nameof(stateStore));
    }

    public async Task ReportAsync(MonitorContinuityReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);

        if (!ReconciliationContinuityPolicy.RequiresReconciliation(report.Status))
        {
            return;
        }

        await _stateStore.RequestAsync(
            report.WatchId,
            report.Reason,
            provider: null,
            report.ObservedAtUtc,
            cancellationToken).ConfigureAwait(false);
    }
}
