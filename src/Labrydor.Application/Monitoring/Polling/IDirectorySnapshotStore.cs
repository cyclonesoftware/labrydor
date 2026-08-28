using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring.Polling;

/// <summary>
/// Durable persistence for polling directory snapshots. Implementations must report an
/// unreadable or unsupported snapshot as <see cref="DirectorySnapshotLoadStatus.Incompatible"/>
/// rather than silently returning no snapshot, so lost state can trigger reconciliation.
/// </summary>
public interface IDirectorySnapshotStore
{
    Task SaveAsync(DirectorySnapshot snapshot, CancellationToken cancellationToken);

    Task<DirectorySnapshotLoad> LoadAsync(WatchId watchId, CancellationToken cancellationToken);

    Task ClearAsync(WatchId watchId, CancellationToken cancellationToken);
}
