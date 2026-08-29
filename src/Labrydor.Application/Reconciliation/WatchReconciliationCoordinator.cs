namespace Labrydor.Application.Reconciliation;

/// <summary>
/// Drives outstanding reconciliation work and exposes reconciliation health. On startup and on each
/// scheduled pass it reconciles every watch that is pending or was left in progress by a crash,
/// which is what makes reconciliation survive an Agent restart. Watches whose target cannot be
/// resolved yet are left pending rather than failed.
/// </summary>
public sealed class WatchReconciliationCoordinator
{
    private readonly IWatchReconciliationStateStore _stateStore;
    private readonly IWatchReconciler _reconciler;
    private readonly IReconciliationTargetResolver _targetResolver;

    public WatchReconciliationCoordinator(
        IWatchReconciliationStateStore stateStore,
        IWatchReconciler reconciler,
        IReconciliationTargetResolver targetResolver)
    {
        _stateStore = stateStore ?? throw new ArgumentNullException(nameof(stateStore));
        _reconciler = reconciler ?? throw new ArgumentNullException(nameof(reconciler));
        _targetResolver = targetResolver ?? throw new ArgumentNullException(nameof(targetResolver));
    }

    /// <summary>
    /// Reconciles every unresolved watch: pending, left in progress by a crash, or previously failed
    /// (retried in case the cause — such as an unavailable root — has cleared). Runs are sequential so
    /// a single Agent only inventories one root at a time. Returns the outcomes for logging and
    /// diagnostics.
    /// </summary>
    public async Task<IReadOnlyList<ReconciliationOutcome>> RunOutstandingAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<WatchReconciliationState> unresolved = await _stateStore
            .ListUnresolvedAsync(cancellationToken)
            .ConfigureAwait(false);

        List<ReconciliationOutcome> outcomes = new();

        foreach (WatchReconciliationState state in unresolved)
        {
            cancellationToken.ThrowIfCancellationRequested();

            ReconciliationTarget? target = await _targetResolver
                .ResolveAsync(state.WatchId, cancellationToken)
                .ConfigureAwait(false);

            if (target is null)
            {
                // The watch is not currently known (for example, no active configuration yet). Leave
                // it pending so it reconciles once the target becomes resolvable.
                continue;
            }

            ReconciliationRequest request = new(
                target.WatchId,
                target.RootPath,
                target.Recursive,
                target.MaxEntries,
                state.Reason);

            outcomes.Add(await _reconciler.ReconcileAsync(request, cancellationToken).ConfigureAwait(false));
        }

        return outcomes;
    }

    /// <summary>
    /// The admin-facing reconciliation health: every watch that is not resolved, with the reason it
    /// is pending, in progress, or failed.
    /// </summary>
    public Task<IReadOnlyList<WatchReconciliationState>> GetUnresolvedAsync(CancellationToken cancellationToken)
        => _stateStore.ListUnresolvedAsync(cancellationToken);
}
