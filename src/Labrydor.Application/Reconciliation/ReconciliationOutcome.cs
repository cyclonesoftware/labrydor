using Labrydor.Domain.Watches;

namespace Labrydor.Application.Reconciliation;

/// <summary>Whether a reconciliation run resolved the watch or left it unhealthy.</summary>
public enum ReconciliationResult
{
    Completed = 0,
    Failed = 1
}

/// <summary>
/// The result of one reconciliation run. <see cref="RecoveredEventCount"/> is the number of recovered
/// filesystem events enqueued from comparing the baseline to the current tree.
/// <see cref="BaselineEstablished"/> is true when there was no prior baseline to compare against, so a
/// new one was captured and no recovered events could be produced.
/// </summary>
public sealed record ReconciliationOutcome(
    WatchId WatchId,
    ReconciliationResult Result,
    int RecoveredEventCount,
    bool BaselineEstablished,
    string? Reason);
