using Labrydor.Application.Runtime;
using Labrydor.Application.Time;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.Health;

/// <summary>
/// Aggregates contributor snapshots into one node-level view. Overall status is the worst component;
/// queue pressure is taken from the queue contributor so SNMP and alerts do not have to re-derive it.
/// </summary>
public sealed class HealthSnapshotProvider : IHealthSnapshotProvider
{
    public const string QueueComponentName = "queue";

    private readonly IReadOnlyList<IHealthContributor> _contributors;
    private readonly LabrydorRuntimeInfo _runtimeInfo;
    private readonly IClock _clock;

    public HealthSnapshotProvider(
        IEnumerable<IHealthContributor> contributors,
        LabrydorRuntimeInfo runtimeInfo,
        IClock clock)
    {
        _contributors = (contributors ?? throw new ArgumentNullException(nameof(contributors))).ToList();
        _runtimeInfo = runtimeInfo ?? throw new ArgumentNullException(nameof(runtimeInfo));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<HealthSnapshot> GetSnapshotAsync(CancellationToken cancellationToken)
    {
        List<HealthComponentSnapshot> components = new(_contributors.Count);

        foreach (IHealthContributor contributor in _contributors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            components.Add(await contributor.ContributeAsync(cancellationToken).ConfigureAwait(false));
        }

        OperationalStatus status = HealthStatusRank.Worst(components.Select(component => component.Status));
        QueuePressureLevel queuePressure = ReadQueuePressure(components);
        LabrydorRuntimeSnapshot runtime = _runtimeInfo.CreateSnapshot(
            Environment.MachineName,
            NodeComponent.LocalAgent,
            status);

        return new HealthSnapshot(
            runtime.NodeName,
            runtime.Version,
            status,
            queuePressure,
            _clock.UtcNow,
            components);
    }

    private static QueuePressureLevel ReadQueuePressure(IReadOnlyList<HealthComponentSnapshot> components)
    {
        HealthComponentSnapshot? queue = components.FirstOrDefault(component =>
            string.Equals(component.Name, QueueComponentName, StringComparison.Ordinal));

        if (queue is null)
        {
            return QueuePressureLevel.None;
        }

        if (queue.Findings.Any(finding => finding.Code == HealthFindingCodes.QueuePressureCritical))
        {
            return QueuePressureLevel.Critical;
        }

        if (queue.Findings.Any(finding => finding.Code == HealthFindingCodes.QueuePressureWarning))
        {
            return QueuePressureLevel.Warning;
        }

        return QueuePressureLevel.None;
    }
}
