using Labrydor.Application.Health;

namespace Labrydor.Application.Snmp;

/// <summary>Maps a health snapshot onto the draft Labrydor MIB scalars for SNMPv2c/v3 polling.</summary>
public sealed class HealthSnmpMetricSource : ISnmpMetricSource
{
    private readonly IHealthSnapshotProvider _health;

    public HealthSnmpMetricSource(IHealthSnapshotProvider health)
    {
        _health = health ?? throw new ArgumentNullException(nameof(health));
    }

    public async Task<IReadOnlyList<SnmpMetricValue>> GetMetricsAsync(CancellationToken cancellationToken)
    {
        HealthSnapshot snapshot = await _health.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        return Map(snapshot);
    }

    public static IReadOnlyList<SnmpMetricValue> Map(HealthSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);

        Dictionary<string, long> queue = Metrics(snapshot, HealthSnapshotProvider.QueueComponentName);
        Dictionary<string, long> watches = Metrics(snapshot, WatchControlHealthContributor.ComponentName);
        Dictionary<string, long> reconciliation = Metrics(snapshot, ReconciliationHealthContributor.ComponentName);
        Dictionary<string, long> workflows = Metrics(snapshot, WorkflowHealthContributor.ComponentName);

        return new[]
        {
            String(LabrydorMib.Node.Name, "nodeName", snapshot.NodeName),
            Integer(LabrydorMib.Node.Status, "nodeStatus", LabrydorMib.ToStatusInteger(snapshot.Status)),
            String(LabrydorMib.Node.Version, "nodeVersion", snapshot.Version),
            Integer(LabrydorMib.Node.OverallHealth, "overallHealth", LabrydorMib.ToStatusInteger(snapshot.Status)),
            Gauge(LabrydorMib.Queue.Pending, "queuePending", queue.GetValueOrDefault("pending")),
            Gauge(LabrydorMib.Queue.Processing, "queueProcessing", queue.GetValueOrDefault("processing")),
            Counter(LabrydorMib.Queue.Processed, "queueProcessed", queue.GetValueOrDefault("processed")),
            Gauge(LabrydorMib.Queue.Failed, "queueFailed", queue.GetValueOrDefault("failed")),
            Integer(LabrydorMib.Queue.Pressure, "queuePressure", LabrydorMib.ToPressureInteger(snapshot.QueuePressure)),
            Gauge(LabrydorMib.Watches.Configured, "watchConfigured", watches.GetValueOrDefault("configured")),
            Gauge(LabrydorMib.Watches.Paused, "watchPaused", watches.GetValueOrDefault("paused")),
            Gauge(LabrydorMib.Watches.Active, "watchActive", watches.GetValueOrDefault("active")),
            Gauge(LabrydorMib.Watches.Reconciling, "watchReconciling", reconciliation.GetValueOrDefault("pending")),
            Gauge(LabrydorMib.Watches.ReconciliationFailed, "watchReconciliationFailed", reconciliation.GetValueOrDefault("failed")),
            Gauge(LabrydorMib.Workflows.Running, "workflowRunning", workflows.GetValueOrDefault("running")),
            Gauge(LabrydorMib.Workflows.Failed, "workflowFailed", workflows.GetValueOrDefault("failed")),
            Gauge(LabrydorMib.Workflows.WaitingRetry, "workflowWaitingRetry", workflows.GetValueOrDefault("waitingRetry")),
            Counter(LabrydorMib.Workflows.ActionsSucceeded, "actionSucceeded", workflows.GetValueOrDefault("actionsSucceeded")),
            Gauge(LabrydorMib.Workflows.ActionsFailed, "actionFailed", workflows.GetValueOrDefault("actionsFailed"))
        };
    }

    private static Dictionary<string, long> Metrics(HealthSnapshot snapshot, string componentName)
    {
        HealthComponentSnapshot? component = snapshot.Components.FirstOrDefault(candidate =>
            string.Equals(candidate.Name, componentName, StringComparison.Ordinal));

        return component is null
            ? new Dictionary<string, long>(0)
            : new Dictionary<string, long>(component.Metrics);
    }

    private static SnmpMetricValue String(string oid, string name, string value)
        => new(oid, name, SnmpValueType.OctetString, value);

    private static SnmpMetricValue Integer(string oid, string name, long value)
        => new(oid, name, SnmpValueType.Integer, value.ToString());

    private static SnmpMetricValue Gauge(string oid, string name, long value)
        => new(oid, name, SnmpValueType.Gauge, value.ToString());

    private static SnmpMetricValue Counter(string oid, string name, long value)
        => new(oid, name, SnmpValueType.Counter, value.ToString());
}
