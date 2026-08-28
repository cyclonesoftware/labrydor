using Labrydor.Application.Monitoring.Polling;

namespace Labrydor.Infrastructure.Monitoring.Polling;

/// <summary>
/// Outcome of one directory scan. <see cref="Bounded"/> is set when the entry cap was reached,
/// meaning the returned entries are incomplete and must not be diffed as authoritative.
/// </summary>
internal sealed record DirectoryScanResult(
    bool RootExists,
    bool Bounded,
    IReadOnlyList<DirectorySnapshotEntry> Entries);
