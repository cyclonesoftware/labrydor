namespace Labrydor.Application.Monitoring.Polling;

public enum DirectorySnapshotLoadStatus
{
    /// <summary>No snapshot has ever been persisted for the watch (cold start).</summary>
    NotFound = 0,

    /// <summary>A compatible snapshot was loaded and can be diffed against.</summary>
    Loaded = 1,

    /// <summary>A snapshot exists but is an unsupported version or could not be read, so the
    /// prior state is effectively lost and reconciliation is required.</summary>
    Incompatible = 2
}

/// <summary>
/// The outcome of attempting to load a persisted directory snapshot. The status distinguishes
/// a genuine first run (<see cref="DirectorySnapshotLoadStatus.NotFound"/>) from lost state
/// (<see cref="DirectorySnapshotLoadStatus.Incompatible"/>), which must not be treated the same.
/// </summary>
public sealed record DirectorySnapshotLoad(
    DirectorySnapshotLoadStatus Status,
    DirectorySnapshot? Snapshot)
{
    public static readonly DirectorySnapshotLoad NotFound = new(DirectorySnapshotLoadStatus.NotFound, null);

    public static readonly DirectorySnapshotLoad Incompatible = new(DirectorySnapshotLoadStatus.Incompatible, null);

    public static DirectorySnapshotLoad Loaded(DirectorySnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return new DirectorySnapshotLoad(DirectorySnapshotLoadStatus.Loaded, snapshot);
    }
}
