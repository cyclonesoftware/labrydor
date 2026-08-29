using Labrydor.Application.Monitoring;
using Labrydor.Domain.Watches;

namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

internal static class ReadDirectoryChangesNotificationTranslator
{
    internal static IReadOnlyList<RawFilesystemChange> Translate(
        WatchId watchId,
        IReadOnlyCollection<ReadDirectoryChangesNotification> notifications,
        IReadOnlyCollection<FilesystemEventKind> acceptedKinds)
    {
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(acceptedKinds);

        List<RawFilesystemChange> changes = new();

        for (int index = 0; index < notifications.Count; index++)
        {
            ReadDirectoryChangesNotification notification = notifications.ElementAt(index);

            if (notification.Action == ReadDirectoryChangesAction.RenamedOldName &&
                index + 1 < notifications.Count)
            {
                ReadDirectoryChangesNotification next = notifications.ElementAt(index + 1);

                if (next.Action == ReadDirectoryChangesAction.RenamedNewName)
                {
                    AddIfAccepted(
                        changes,
                        watchId,
                        ResolveRenameKind(next.Path, acceptedKinds),
                        next.Path,
                        notification.Path,
                        next.ObservedAtUtc,
                        acceptedKinds);
                    index++;
                    continue;
                }
            }

            AddNotification(changes, watchId, notification, acceptedKinds);
        }

        return changes;
    }

    private static void AddNotification(
        List<RawFilesystemChange> changes,
        WatchId watchId,
        ReadDirectoryChangesNotification notification,
        IReadOnlyCollection<FilesystemEventKind> acceptedKinds)
    {
        FilesystemEventKind? kind = notification.Action switch
        {
            ReadDirectoryChangesAction.Added => ResolveKind(
                notification.Path,
                FilesystemEventKind.FileCreated,
                FilesystemEventKind.DirectoryCreated,
                acceptedKinds),
            ReadDirectoryChangesAction.Removed => ResolveKind(
                notification.Path,
                FilesystemEventKind.FileDeleted,
                FilesystemEventKind.DirectoryDeleted,
                acceptedKinds),
            ReadDirectoryChangesAction.Modified => ResolveKind(
                notification.Path,
                FilesystemEventKind.FileModified,
                FilesystemEventKind.DirectoryModified,
                acceptedKinds),
            ReadDirectoryChangesAction.RenamedNewName => ResolveRenameKind(notification.Path, acceptedKinds),
            ReadDirectoryChangesAction.RenamedOldName => ResolveKind(
                notification.Path,
                FilesystemEventKind.FileDeleted,
                FilesystemEventKind.DirectoryDeleted,
                acceptedKinds),
            _ => null
        };

        AddIfAccepted(
            changes,
            watchId,
            kind,
            notification.Path,
            PreviousPath: null,
            notification.ObservedAtUtc,
            acceptedKinds);
    }

    private static FilesystemEventKind? ResolveRenameKind(
        string path,
        IReadOnlyCollection<FilesystemEventKind> acceptedKinds)
        => ResolveKind(path, FilesystemEventKind.FileRenamed, FilesystemEventKind.DirectoryRenamed, acceptedKinds);

    private static FilesystemEventKind? ResolveKind(
        string path,
        FilesystemEventKind fileKind,
        FilesystemEventKind directoryKind,
        IReadOnlyCollection<FilesystemEventKind> acceptedKinds)
    {
        if (Directory.Exists(path))
        {
            return directoryKind;
        }

        if (File.Exists(path))
        {
            return fileKind;
        }

        if (acceptedKinds.Contains(fileKind))
        {
            return fileKind;
        }

        if (acceptedKinds.Contains(directoryKind))
        {
            return directoryKind;
        }

        return fileKind;
    }

    private static void AddIfAccepted(
        List<RawFilesystemChange> changes,
        WatchId watchId,
        FilesystemEventKind? kind,
        string path,
        string? PreviousPath,
        DateTimeOffset observedAtUtc,
        IReadOnlyCollection<FilesystemEventKind> acceptedKinds)
    {
        if (kind is null || !acceptedKinds.Contains(kind.Value))
        {
            return;
        }

        changes.Add(new RawFilesystemChange(watchId, kind.Value, path, PreviousPath, observedAtUtc));
    }
}
