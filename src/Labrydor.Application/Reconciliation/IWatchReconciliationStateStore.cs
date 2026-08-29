using Labrydor.Domain.Watches;

namespace Labrydor.Application.Reconciliation;

/// <summary>
/// Durable persistence for per-watch reconciliation state. The state must outlive the process so
/// a continuity gap detected before a crash is still reconciled after restart.
/// </summary>
public interface IWatchReconciliationStateStore
{
    /// <summary>
    /// Records that reconciliation is required for a watch. Idempotent: a request never downgrades
    /// an in-progress reconciliation, and repeated requests keep the watch pending rather than
    /// resetting progress. A watch that was previously completed or failed is moved back to
    /// <see cref="ReconciliationStatus.Pending"/>.
    /// </summary>
    Task RequestAsync(
        WatchId watchId,
        string? reason,
        string? provider,
        DateTimeOffset requestedAtUtc,
        CancellationToken cancellationToken);

    /// <summary>Marks a watch as actively reconciling and increments the attempt counter.</summary>
    Task BeginAsync(
        WatchId watchId,
        DateTimeOffset startedAtUtc,
        CancellationToken cancellationToken);

    /// <summary>Marks reconciliation completed so the watch may resume normal processing.</summary>
    Task CompleteAsync(
        WatchId watchId,
        DateTimeOffset completedAtUtc,
        CancellationToken cancellationToken);

    /// <summary>Marks reconciliation failed and retains the reason for admin-facing health.</summary>
    Task FailAsync(
        WatchId watchId,
        string error,
        DateTimeOffset failedAtUtc,
        CancellationToken cancellationToken);

    Task<WatchReconciliationState?> GetAsync(WatchId watchId, CancellationToken cancellationToken);

    /// <summary>
    /// Returns every watch that is not resolved (pending, in progress, or failed), newest request
    /// first. Used both to drive outstanding reconciliation work and to surface health.
    /// </summary>
    Task<IReadOnlyList<WatchReconciliationState>> ListUnresolvedAsync(CancellationToken cancellationToken);
}
