using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring.Polling;

/// <summary>
/// A point-in-time capture of the files and directories under a watch root. Persisted
/// between polling cycles (and across Agent restarts) so the next scan can be diffed against
/// the previous state.
/// </summary>
public sealed record DirectorySnapshot
{
    /// <summary>
    /// The snapshot serialization/shape version. A persisted snapshot whose version differs
    /// from this value is treated as incompatible and triggers reconciliation rather than a
    /// silent, possibly-wrong diff.
    /// </summary>
    public const int CurrentFormatVersion = 1;

    public DirectorySnapshot(
        WatchId watchId,
        int formatVersion,
        DateTimeOffset capturedAtUtc,
        IReadOnlyList<DirectorySnapshotEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);

        WatchId = watchId;
        FormatVersion = formatVersion;
        CapturedAtUtc = capturedAtUtc;
        Entries = entries;
    }

    public WatchId WatchId { get; }

    public int FormatVersion { get; }

    public DateTimeOffset CapturedAtUtc { get; }

    public IReadOnlyList<DirectorySnapshotEntry> Entries { get; }

    public bool IsCompatible => FormatVersion == CurrentFormatVersion;

    public static DirectorySnapshot Create(
        WatchId watchId,
        DateTimeOffset capturedAtUtc,
        IReadOnlyList<DirectorySnapshotEntry> entries)
        => new(watchId, CurrentFormatVersion, capturedAtUtc, entries);
}
