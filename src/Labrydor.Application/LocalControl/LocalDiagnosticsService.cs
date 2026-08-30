using Labrydor.Application.Events;
using Labrydor.Application.Reconciliation;
using Labrydor.Application.Runtime;
using Labrydor.Domain.Nodes;

namespace Labrydor.Application.LocalControl;

/// <summary>An exportable diagnostics snapshot for the single local Agent.</summary>
public sealed record LocalDiagnosticsSnapshot(
    LabrydorRuntimeSnapshot Runtime,
    FilesystemEventStoreSummary EventSummary,
    IReadOnlyList<WatchReconciliationState> UnresolvedReconciliations);

/// <summary>Assembles a diagnostics snapshot from the local runtime, event queue, and reconciliation state.</summary>
public sealed class LocalDiagnosticsService
{
    private readonly LabrydorRuntimeInfo _runtimeInfo;
    private readonly IFilesystemEventStore _eventStore;
    private readonly IWatchReconciliationStateStore _reconciliationStore;

    public LocalDiagnosticsService(
        LabrydorRuntimeInfo runtimeInfo,
        IFilesystemEventStore eventStore,
        IWatchReconciliationStateStore reconciliationStore)
    {
        _runtimeInfo = runtimeInfo ?? throw new ArgumentNullException(nameof(runtimeInfo));
        _eventStore = eventStore ?? throw new ArgumentNullException(nameof(eventStore));
        _reconciliationStore = reconciliationStore ?? throw new ArgumentNullException(nameof(reconciliationStore));
    }

    public async Task<LocalDiagnosticsSnapshot> CreateAsync(CancellationToken cancellationToken)
    {
        FilesystemEventStoreSummary summary = await _eventStore.GetSummaryAsync(cancellationToken).ConfigureAwait(false);
        IReadOnlyList<WatchReconciliationState> unresolved = await _reconciliationStore
            .ListUnresolvedAsync(cancellationToken)
            .ConfigureAwait(false);

        LabrydorRuntimeSnapshot runtime = _runtimeInfo.CreateSnapshot(
            Environment.MachineName,
            NodeComponent.LocalController,
            OperationalStatus.Healthy);

        return new LocalDiagnosticsSnapshot(runtime, summary, unresolved);
    }
}
