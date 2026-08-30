using Labrydor.Application.Events;
using Labrydor.Application.Health;
using Labrydor.Application.Reconciliation;
using Labrydor.Application.Runtime;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.LocalControl;

/// <summary>An exportable diagnostics snapshot for the single local Agent.</summary>
public sealed record LocalDiagnosticsSnapshot(
    LabrydorRuntimeSnapshot Runtime,
    HealthSnapshot Health,
    FilesystemEventStoreSummary EventSummary,
    IReadOnlyList<WatchReconciliationState> UnresolvedReconciliations);

/// <summary>Assembles a diagnostics snapshot from the local runtime, health, event queue, and reconciliation state.</summary>
public sealed class LocalDiagnosticsService
{
    private readonly LabrydorRuntimeInfo _runtimeInfo;
    private readonly IHealthSnapshotProvider _health;
    private readonly IFilesystemEventStore _eventStore;
    private readonly IWatchReconciliationStateStore _reconciliationStore;

    public LocalDiagnosticsService(
        LabrydorRuntimeInfo runtimeInfo,
        IHealthSnapshotProvider health,
        IFilesystemEventStore eventStore,
        IWatchReconciliationStateStore reconciliationStore)
    {
        _runtimeInfo = runtimeInfo ?? throw new ArgumentNullException(nameof(runtimeInfo));
        _health = health ?? throw new ArgumentNullException(nameof(health));
        _eventStore = eventStore ?? throw new ArgumentNullException(nameof(eventStore));
        _reconciliationStore = reconciliationStore ?? throw new ArgumentNullException(nameof(reconciliationStore));
    }

    public async Task<LocalDiagnosticsSnapshot> CreateAsync(CancellationToken cancellationToken)
    {
        HealthSnapshot health = await _health.GetSnapshotAsync(cancellationToken).ConfigureAwait(false);
        FilesystemEventStoreSummary summary = await _eventStore.GetSummaryAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WatchReconciliationState> unresolved = await _reconciliationStore
            .ListUnresolvedAsync(cancellationToken)
            .ConfigureAwait(false);

        LabrydorRuntimeSnapshot runtime = _runtimeInfo.CreateSnapshot(
            Environment.MachineName,
            NodeComponent.LocalController,
            health.Status);

        return new LocalDiagnosticsSnapshot(runtime, health, summary, unresolved);
    }
}
