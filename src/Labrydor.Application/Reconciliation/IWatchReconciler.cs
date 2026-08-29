namespace Labrydor.Application.Reconciliation;

/// <summary>
/// Executes a single reconciliation for a watch: transition to in-progress, inventory the root,
/// compare against the baseline, enqueue recovered events, and record the terminal state.
/// </summary>
public interface IWatchReconciler
{
    Task<ReconciliationOutcome> ReconcileAsync(ReconciliationRequest request, CancellationToken cancellationToken);
}
