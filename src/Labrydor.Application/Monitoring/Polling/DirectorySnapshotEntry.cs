namespace Labrydor.Application.Monitoring.Polling;

/// <summary>
/// One entry in a directory snapshot. For files, <see cref="Length"/> and
/// <see cref="LastWriteTimeUtc"/> are the change-detection signals; directories carry a
/// zero length.
/// </summary>
public sealed record DirectorySnapshotEntry(
    string Path,
    bool IsDirectory,
    long Length,
    DateTimeOffset LastWriteTimeUtc);
