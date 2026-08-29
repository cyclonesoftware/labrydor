namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

public sealed record ReadDirectoryChangesReadRequest(
    bool IncludeSubdirectories,
    uint NotifyFilter,
    int BufferSize);

public sealed record ReadDirectoryChangesReadResult(
    bool Overflowed,
    IReadOnlyCollection<ReadDirectoryChangesNotification> Notifications);

public sealed record ReadDirectoryChangesNotification(
    ReadDirectoryChangesAction Action,
    string Path,
    DateTimeOffset ObservedAtUtc);

public enum ReadDirectoryChangesAction
{
    Added = 1,
    Removed = 2,
    Modified = 3,
    RenamedOldName = 4,
    RenamedNewName = 5
}
