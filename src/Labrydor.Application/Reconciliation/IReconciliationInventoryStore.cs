using Labrydor.Application.Monitoring.Polling;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Reconciliation;

/// <summary>
/// Durable persistence for the reconciliation baseline: the last authoritative inventory of a watch
/// root that reconciliation captured. The next reconciliation diffs the current filesystem against
/// this baseline to generate recovered events.
/// </summary>
/// <remarks>
/// This is deliberately separate from the polling snapshot store. Native providers (USN,
/// ReadDirectoryChangesW) keep positional checkpoints rather than directory snapshots, so
/// reconciliation owns its own baseline that applies to every provider. Implementations must report
/// an unreadable or unsupported baseline as <see cref="DirectorySnapshotLoadStatus.Incompatible"/>
/// rather than silently returning nothing, so lost state does not masquerade as a clean comparison.
/// </remarks>
public interface IReconciliationInventoryStore
{
    Task SaveAsync(DirectorySnapshot inventory, CancellationToken cancellationToken);

    Task<DirectorySnapshotLoad> LoadAsync(WatchId watchId, CancellationToken cancellationToken);

    Task ClearAsync(WatchId watchId, CancellationToken cancellationToken);
}
