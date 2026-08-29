using Labrydor.Domain.Watches;

namespace Labrydor.Application.Reconciliation;

/// <summary>
/// The resolved information needed to reconcile a watch: where to inventory and with what bounds.
/// </summary>
public sealed record ReconciliationTarget(
    WatchId WatchId,
    string RootPath,
    bool Recursive,
    int MaxEntries);
