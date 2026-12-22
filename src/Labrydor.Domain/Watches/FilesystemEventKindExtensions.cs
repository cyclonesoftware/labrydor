namespace Labrydor.Domain.Watches;

/// <summary>
/// Helpers for mapping watch-level <see cref="FilesystemEventKind"/> selections (including composite
/// kinds such as <see cref="FilesystemEventKind.FileDone"/>) to raw monitoring, readiness, and
/// workflow dispatch behavior.
/// </summary>
public static class FilesystemEventKindExtensions
{
    /// <summary>
    /// Expands watch-level event selections into the raw filesystem event kinds that monitoring
    /// providers must observe.
    /// </summary>
    public static IReadOnlyCollection<FilesystemEventKind> ExpandForMonitoring(
        this IEnumerable<FilesystemEventKind> eventKinds)
    {
        ArgumentNullException.ThrowIfNull(eventKinds);

        HashSet<FilesystemEventKind> expanded = new();
        foreach (FilesystemEventKind kind in eventKinds)
        {
            if (kind == FilesystemEventKind.FileDone)
            {
                expanded.Add(FilesystemEventKind.FileCreated);
                expanded.Add(FilesystemEventKind.FileModified);
                expanded.Add(FilesystemEventKind.FileRenamed);
            }
            else
            {
                expanded.Add(kind);
            }
        }

        return expanded.ToArray();
    }

    /// <summary>
    /// Returns true when a watch's configured <paramref name="watchEventKinds"/> should trigger on
    /// an observed <paramref name="observedKind"/>.
    /// </summary>
    public static bool MatchesWatchSelection(
        this IEnumerable<FilesystemEventKind> watchEventKinds,
        FilesystemEventKind observedKind)
    {
        ArgumentNullException.ThrowIfNull(watchEventKinds);

        bool hasFileDone = false;
        foreach (FilesystemEventKind kind in watchEventKinds)
        {
            if (kind == observedKind)
            {
                return true;
            }

            if (kind == FilesystemEventKind.FileDone)
            {
                hasFileDone = true;
            }
        }

        return hasFileDone && IsFileDoneSourceKind(observedKind);
    }

    /// <summary>
    /// Returns true when <paramref name="watchEventKinds"/> requires exclusive file access before
    /// considering an event of <paramref name="observedKind"/> ready for dispatch.
    /// </summary>
    public static bool RequiresExclusiveAccess(
        this IEnumerable<FilesystemEventKind> watchEventKinds,
        FilesystemEventKind observedKind)
    {
        ArgumentNullException.ThrowIfNull(watchEventKinds);

        return IsFileDoneSourceKind(observedKind)
            && watchEventKinds.Contains(FilesystemEventKind.FileDone);
    }

    private static bool IsFileDoneSourceKind(FilesystemEventKind kind)
        => kind is FilesystemEventKind.FileCreated or FilesystemEventKind.FileRenamed;
}
