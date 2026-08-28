using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring.Polling;

/// <summary>
/// Deterministic diff between two directory snapshots. Produces the raw filesystem changes a
/// polling provider should enqueue: creates, deletes, and (for files) modifications, plus a
/// conservative rename inference where a delete and a create unambiguously describe the same
/// file moved. Directory modified-time churn is intentionally ignored, since child changes
/// already surface as their own events.
/// </summary>
public static class DirectorySnapshotDiffer
{
    private static readonly StringComparer PathComparer = StringComparer.OrdinalIgnoreCase;

    public static IReadOnlyList<RawFilesystemChange> Diff(
        WatchId watchId,
        DirectorySnapshot previous,
        DirectorySnapshot current,
        DateTimeOffset observedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(previous);
        ArgumentNullException.ThrowIfNull(current);

        Dictionary<string, DirectorySnapshotEntry> previousByPath = Index(previous.Entries);
        Dictionary<string, DirectorySnapshotEntry> currentByPath = Index(current.Entries);

        List<DirectorySnapshotEntry> created = currentByPath.Values
            .Where(entry => !previousByPath.ContainsKey(entry.Path))
            .ToList();
        List<DirectorySnapshotEntry> deleted = previousByPath.Values
            .Where(entry => !currentByPath.ContainsKey(entry.Path))
            .ToList();

        List<RawFilesystemChange> changes = new();

        // Rename inference: pair a deleted file with a created file only when their
        // (length, last-write) identity is unique on both sides, so ambiguous moves are not
        // mislabeled.
        foreach ((DirectorySnapshotEntry deletedFile, DirectorySnapshotEntry createdFile) in
                 MatchRenamedFiles(created, deleted))
        {
            created.Remove(createdFile);
            deleted.Remove(deletedFile);
            changes.Add(new RawFilesystemChange(
                watchId,
                FilesystemEventKind.FileRenamed,
                createdFile.Path,
                deletedFile.Path,
                observedAtUtc));
        }

        foreach (DirectorySnapshotEntry entry in created)
        {
            changes.Add(new RawFilesystemChange(
                watchId,
                entry.IsDirectory ? FilesystemEventKind.DirectoryCreated : FilesystemEventKind.FileCreated,
                entry.Path,
                null,
                observedAtUtc));
        }

        foreach (DirectorySnapshotEntry currentEntry in currentByPath.Values)
        {
            if (!previousByPath.TryGetValue(currentEntry.Path, out DirectorySnapshotEntry? previousEntry))
            {
                continue;
            }

            if (!currentEntry.IsDirectory && IsFileModified(previousEntry, currentEntry))
            {
                changes.Add(new RawFilesystemChange(
                    watchId,
                    FilesystemEventKind.FileModified,
                    currentEntry.Path,
                    null,
                    observedAtUtc));
            }
        }

        foreach (DirectorySnapshotEntry entry in deleted)
        {
            changes.Add(new RawFilesystemChange(
                watchId,
                entry.IsDirectory ? FilesystemEventKind.DirectoryDeleted : FilesystemEventKind.FileDeleted,
                entry.Path,
                null,
                observedAtUtc));
        }

        return changes
            .OrderBy(change => change.Path, PathComparer)
            .ThenBy(change => (int)change.Kind)
            .ToList();
    }

    private static IEnumerable<(DirectorySnapshotEntry Deleted, DirectorySnapshotEntry Created)> MatchRenamedFiles(
        IReadOnlyCollection<DirectorySnapshotEntry> created,
        IReadOnlyCollection<DirectorySnapshotEntry> deleted)
    {
        List<DirectorySnapshotEntry> createdFiles = created.Where(entry => !entry.IsDirectory).ToList();
        List<DirectorySnapshotEntry> deletedFiles = deleted.Where(entry => !entry.IsDirectory).ToList();

        foreach (DirectorySnapshotEntry createdFile in createdFiles)
        {
            (long Length, DateTimeOffset LastWriteTimeUtc) key = (createdFile.Length, createdFile.LastWriteTimeUtc);

            bool createdUnique = createdFiles.Count(entry => KeyOf(entry) == key) == 1;
            List<DirectorySnapshotEntry> deletedMatches = deletedFiles.Where(entry => KeyOf(entry) == key).ToList();

            if (createdUnique && deletedMatches.Count == 1)
            {
                yield return (deletedMatches[0], createdFile);
            }
        }
    }

    private static (long Length, DateTimeOffset LastWriteTimeUtc) KeyOf(DirectorySnapshotEntry entry)
        => (entry.Length, entry.LastWriteTimeUtc);

    private static bool IsFileModified(DirectorySnapshotEntry previous, DirectorySnapshotEntry current)
        => previous.Length != current.Length || previous.LastWriteTimeUtc != current.LastWriteTimeUtc;

    private static Dictionary<string, DirectorySnapshotEntry> Index(IReadOnlyList<DirectorySnapshotEntry> entries)
    {
        Dictionary<string, DirectorySnapshotEntry> index = new(PathComparer);

        foreach (DirectorySnapshotEntry entry in entries)
        {
            index[entry.Path] = entry;
        }

        return index;
    }
}
