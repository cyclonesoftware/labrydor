using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Reconciliation;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Reconciliation;

internal sealed class InMemoryReconciliationInventoryStore : IReconciliationInventoryStore
{
    private readonly Dictionary<WatchId, DirectorySnapshot> _inventories = new();

    /// <summary>When set for a watch, <see cref="LoadAsync"/> reports the baseline as incompatible.</summary>
    public HashSet<WatchId> Incompatible { get; } = new();

    public int SaveCount { get; private set; }

    public Task SaveAsync(DirectorySnapshot inventory, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(inventory);
        _inventories[inventory.WatchId] = inventory;
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task<DirectorySnapshotLoad> LoadAsync(WatchId watchId, CancellationToken cancellationToken)
    {
        if (Incompatible.Contains(watchId))
        {
            return Task.FromResult(DirectorySnapshotLoad.Incompatible);
        }

        return Task.FromResult(_inventories.TryGetValue(watchId, out DirectorySnapshot? snapshot)
            ? DirectorySnapshotLoad.Loaded(snapshot)
            : DirectorySnapshotLoad.NotFound);
    }

    public Task ClearAsync(WatchId watchId, CancellationToken cancellationToken)
    {
        _inventories.Remove(watchId);
        return Task.CompletedTask;
    }
}
