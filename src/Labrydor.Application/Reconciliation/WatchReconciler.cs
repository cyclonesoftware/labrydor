using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Time;

namespace Labrydor.Application.Reconciliation;

/// <summary>
/// Compares the actual filesystem against the reconciliation baseline and enqueues recovered events,
/// driving the reconciliation state machine for one watch.
///
/// The run is at-least-once: recovered events are enqueued, then the baseline is saved, then the
/// state is marked completed. A crash or cancellation before completion leaves the state
/// <see cref="ReconciliationStatus.InProgress"/> so a restart re-runs it. Re-running diffs against
/// the same (not-yet-updated) baseline, so events are never lost even though a recovered event may be
/// enqueued more than once; downstream correlation is responsible for de-duplication.
///
/// A missing or bounded root is a failure, not a success: the watch stays unhealthy with a reason
/// instead of being silently marked reconciled against an incomplete view.
/// </summary>
public sealed class WatchReconciler : IWatchReconciler
{
    private readonly IWatchReconciliationStateStore _stateStore;
    private readonly IReconciliationInventoryStore _inventoryStore;
    private readonly IDirectoryInventoryScanner _scanner;
    private readonly IRawFilesystemEventSink _sink;
    private readonly IClock _clock;

    public WatchReconciler(
        IWatchReconciliationStateStore stateStore,
        IReconciliationInventoryStore inventoryStore,
        IDirectoryInventoryScanner scanner,
        IRawFilesystemEventSink sink,
        IClock clock)
    {
        _stateStore = stateStore ?? throw new ArgumentNullException(nameof(stateStore));
        _inventoryStore = inventoryStore ?? throw new ArgumentNullException(nameof(inventoryStore));
        _scanner = scanner ?? throw new ArgumentNullException(nameof(scanner));
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<ReconciliationOutcome> ReconcileAsync(
        ReconciliationRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        await _stateStore.BeginAsync(request.WatchId, _clock.UtcNow, cancellationToken).ConfigureAwait(false);

        DirectoryInventoryScan scan = await _scanner
            .ScanAsync(request.RootPath, request.Recursive, request.MaxEntries, cancellationToken)
            .ConfigureAwait(false);

        if (!scan.RootExists)
        {
            return await FailAsync(
                request,
                $"Watch root '{request.RootPath}' is not currently available; reconciliation cannot complete.",
                cancellationToken).ConfigureAwait(false);
        }

        if (scan.Bounded)
        {
            return await FailAsync(
                request,
                $"Watch root '{request.RootPath}' exceeded the reconciliation inventory bound of {request.MaxEntries} entries; reconciliation cannot complete.",
                cancellationToken).ConfigureAwait(false);
        }

        DateTimeOffset observedAtUtc = _clock.UtcNow;
        DirectorySnapshot current = DirectorySnapshot.Create(request.WatchId, observedAtUtc, scan.Entries);

        DirectorySnapshotLoad baseline = await _inventoryStore
            .LoadAsync(request.WatchId, cancellationToken)
            .ConfigureAwait(false);

        int recovered = 0;
        bool baselineEstablished = baseline.Status != DirectorySnapshotLoadStatus.Loaded;

        if (baseline.Status == DirectorySnapshotLoadStatus.Loaded)
        {
            IReadOnlyList<RawFilesystemChange> changes = DirectorySnapshotDiffer.Diff(
                request.WatchId,
                baseline.Snapshot!,
                current,
                observedAtUtc);

            foreach (RawFilesystemChange change in changes)
            {
                await _sink.EnqueueAsync(change, cancellationToken).ConfigureAwait(false);
                recovered++;
            }
        }

        await _inventoryStore.SaveAsync(current, cancellationToken).ConfigureAwait(false);
        await _stateStore.CompleteAsync(request.WatchId, _clock.UtcNow, cancellationToken).ConfigureAwait(false);

        return new ReconciliationOutcome(
            request.WatchId,
            ReconciliationResult.Completed,
            recovered,
            baselineEstablished,
            request.Reason);
    }

    private async Task<ReconciliationOutcome> FailAsync(
        ReconciliationRequest request,
        string error,
        CancellationToken cancellationToken)
    {
        await _stateStore.FailAsync(request.WatchId, error, _clock.UtcNow, cancellationToken).ConfigureAwait(false);
        return new ReconciliationOutcome(
            request.WatchId,
            ReconciliationResult.Failed,
            RecoveredEventCount: 0,
            BaselineEstablished: false,
            error);
    }
}
