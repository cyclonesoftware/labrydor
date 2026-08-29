using Labrydor.Domain.Watches;

namespace Labrydor.Application.Reconciliation;

/// <summary>
/// A single unit of reconciliation work: inventory the watch root, compare it to the reconciliation
/// baseline, and enqueue recovered events. The bounds are carried explicitly so the reconciler stays
/// deterministic and free of configuration lookups.
/// </summary>
public sealed record ReconciliationRequest(
    WatchId WatchId,
    string RootPath,
    bool Recursive,
    int MaxEntries,
    string? Reason);
