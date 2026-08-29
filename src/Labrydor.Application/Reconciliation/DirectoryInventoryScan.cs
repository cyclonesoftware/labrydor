using Labrydor.Application.Monitoring.Polling;

namespace Labrydor.Application.Reconciliation;

/// <summary>
/// The result of inventorying a watch root for reconciliation. <see cref="RootExists"/> is false
/// when the root is currently unavailable, and <see cref="Bounded"/> is true when the entry cap was
/// hit — in both cases the entries are not an authoritative view of the tree and reconciliation must
/// not treat them as complete.
/// </summary>
public sealed record DirectoryInventoryScan(
    bool RootExists,
    bool Bounded,
    IReadOnlyList<DirectorySnapshotEntry> Entries);
