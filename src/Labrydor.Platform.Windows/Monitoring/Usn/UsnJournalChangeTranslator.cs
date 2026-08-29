using Labrydor.Application.Monitoring;
using Labrydor.Domain.Watches;

namespace Labrydor.Platform.Windows.Monitoring.Usn;

internal static class UsnJournalChangeTranslator
{
    private const uint DirectoryAttribute = 0x00000010;

    internal static RawFilesystemChange? Translate(
        WatchId watchId,
        UsnJournalRecord record,
        IReadOnlyCollection<FilesystemEventKind> acceptedKinds)
    {
        ArgumentNullException.ThrowIfNull(record);
        ArgumentNullException.ThrowIfNull(acceptedKinds);

        bool isDirectory = (record.FileAttributes & DirectoryAttribute) == DirectoryAttribute;
        FilesystemEventKind? kind = GetKind(record.Reason, isDirectory);

        if (kind is null || !acceptedKinds.Contains(kind.Value))
        {
            return null;
        }

        return new RawFilesystemChange(
            watchId,
            kind.Value,
            record.Path,
            record.PreviousPath,
            record.ObservedAtUtc);
    }

    private static FilesystemEventKind? GetKind(uint reason, bool isDirectory)
    {
        if ((reason & UsnJournalReason.RenameNewName) == UsnJournalReason.RenameNewName)
        {
            return isDirectory ? FilesystemEventKind.DirectoryRenamed : FilesystemEventKind.FileRenamed;
        }

        if ((reason & UsnJournalReason.FileCreate) == UsnJournalReason.FileCreate)
        {
            return isDirectory ? FilesystemEventKind.DirectoryCreated : FilesystemEventKind.FileCreated;
        }

        if ((reason & UsnJournalReason.FileDelete) == UsnJournalReason.FileDelete)
        {
            return isDirectory ? FilesystemEventKind.DirectoryDeleted : FilesystemEventKind.FileDeleted;
        }

        const uint modifiedReasons =
            UsnJournalReason.DataOverwrite |
            UsnJournalReason.DataExtend |
            UsnJournalReason.DataTruncation |
            UsnJournalReason.BasicInfoChange |
            UsnJournalReason.SecurityChange;

        if ((reason & modifiedReasons) != 0)
        {
            return isDirectory ? FilesystemEventKind.DirectoryModified : FilesystemEventKind.FileModified;
        }

        return null;
    }
}
