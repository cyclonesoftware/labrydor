using Labrydor.Domain.Watches;

namespace Labrydor.Application.Reconciliation;

/// <summary>
/// The durable reconciliation record for a watch. This is the source of truth the Agent uses to
/// decide whether a watch may resume normal processing, and it is admin-facing: <see cref="Reason"/>
/// and <see cref="LastError"/> explain why a watch is reconciling or why reconciliation failed.
/// </summary>
public sealed record WatchReconciliationState(
    WatchId WatchId,
    ReconciliationStatus Status,
    string? Reason,
    string? Provider,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    int Attempts,
    string? LastError)
{
    /// <summary>
    /// True while the watch cannot be considered healthy: reconciliation is pending, running, or
    /// failed. Only <see cref="ReconciliationStatus.Completed"/> and
    /// <see cref="ReconciliationStatus.NotRequired"/> clear this.
    /// </summary>
    public bool IsUnresolved => Status is ReconciliationStatus.Pending
        or ReconciliationStatus.InProgress
        or ReconciliationStatus.Failed;
}
