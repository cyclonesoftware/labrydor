using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Reconciliation;

namespace Labrydor.Application.Tests.Reconciliation;

/// <summary>
/// Configurable <see cref="IDirectoryInventoryScanner"/>. Returns a preset scan result, or throws a
/// preset exception to simulate cancellation mid-scan.
/// </summary>
internal sealed class FakeDirectoryInventoryScanner : IDirectoryInventoryScanner
{
    private readonly Func<CancellationToken, DirectoryInventoryScan> _behavior;

    public FakeDirectoryInventoryScanner(DirectoryInventoryScan result)
    {
        _behavior = _ => result;
    }

    public FakeDirectoryInventoryScanner(Func<CancellationToken, DirectoryInventoryScan> behavior)
    {
        _behavior = behavior;
    }

    public int ScanCount { get; private set; }

    public Task<DirectoryInventoryScan> ScanAsync(
        string rootPath,
        bool recursive,
        int maxEntries,
        CancellationToken cancellationToken)
    {
        ScanCount++;
        return Task.FromResult(_behavior(cancellationToken));
    }

    public static DirectoryInventoryScan Tree(params DirectorySnapshotEntry[] entries)
        => new(RootExists: true, Bounded: false, entries);

    public static DirectoryInventoryScan MissingRoot()
        => new(RootExists: false, Bounded: false, Array.Empty<DirectorySnapshotEntry>());

    public static DirectoryInventoryScan Bounded(params DirectorySnapshotEntry[] entries)
        => new(RootExists: true, Bounded: true, entries);
}
