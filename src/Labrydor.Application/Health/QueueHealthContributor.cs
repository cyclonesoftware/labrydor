using Labrydor.Application.Events;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Health;

/// <summary>
/// Reports durable raw-event queue depth. Pending work is a warning before it is a failure so operators
/// can react to an event storm without waiting for the Agent to fall over. Claimed-but-unfinished
/// events are a separate warning: they often mean a crash left rows in processing.
/// </summary>
public sealed class QueueHealthContributor : IHealthContributor
{
    private readonly IFilesystemEventStore _eventStore;
    private readonly HealthOptions _options;

    public QueueHealthContributor(IFilesystemEventStore eventStore, HealthOptions options)
    {
        _eventStore = eventStore ?? throw new ArgumentNullException(nameof(eventStore));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public string Name => HealthSnapshotProvider.QueueComponentName;

    public async Task<HealthComponentSnapshot> ContributeAsync(CancellationToken cancellationToken)
    {
        FilesystemEventStoreSummary summary = await _eventStore.GetSummaryAsync(cancellationToken).ConfigureAwait(false);

        Dictionary<string, long> metrics = new(4)
        {
            ["pending"] = summary.PendingCount,
            ["processing"] = summary.ProcessingCount,
            ["processed"] = summary.ProcessedCount,
            ["failed"] = summary.FailedCount
        };

        List<HealthFinding> findings = new();
        OperationalStatus status = OperationalStatus.Healthy;

        if (summary.PendingCount >= _options.QueueCriticalPendingCount)
        {
            status = HealthStatusRank.Worst(status, OperationalStatus.Degraded);
            findings.Add(new HealthFinding(
                HealthFindingCodes.QueuePressureCritical,
                OperationalStatus.Degraded,
                $"Raw event queue pending count {summary.PendingCount} reached the critical threshold {_options.QueueCriticalPendingCount}."));
        }
        else if (summary.PendingCount >= _options.QueueWarningPendingCount)
        {
            status = HealthStatusRank.Worst(status, OperationalStatus.Warning);
            findings.Add(new HealthFinding(
                HealthFindingCodes.QueuePressureWarning,
                OperationalStatus.Warning,
                $"Raw event queue pending count {summary.PendingCount} reached the warning threshold {_options.QueueWarningPendingCount}."));
        }

        if (summary.ProcessingCount >= _options.QueueWarningProcessingCount)
        {
            status = HealthStatusRank.Worst(status, OperationalStatus.Warning);
            findings.Add(new HealthFinding(
                HealthFindingCodes.QueueProcessingBacklog,
                OperationalStatus.Warning,
                $"Raw event queue has {summary.ProcessingCount} claimed events that have not finished; a crash or stalled handler may have left work stuck."));
        }

        if (summary.FailedCount > 0)
        {
            status = HealthStatusRank.Worst(status, OperationalStatus.Warning);
            findings.Add(new HealthFinding(
                HealthFindingCodes.FailedEvents,
                OperationalStatus.Warning,
                $"Raw event queue has {summary.FailedCount} failed event(s). Failed events are retained and visible; they are not retried automatically."));
        }

        string summaryText = status == OperationalStatus.Healthy
            ? $"Queue is healthy ({summary.PendingCount} pending, {summary.ProcessingCount} processing, {summary.FailedCount} failed)."
            : string.Join(" ", findings.Select(finding => finding.Message));

        return new HealthComponentSnapshot(Name, status, summaryText, findings, metrics);
    }
}
