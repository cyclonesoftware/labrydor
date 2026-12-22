namespace Labrydor.Domain.Watches;

public enum FilesystemEventKind
{
    FileCreated = 1,
    FileModified = 2,
    FileDeleted = 3,
    FileRenamed = 4,
    DirectoryCreated = 5,
    DirectoryModified = 6,
    DirectoryDeleted = 7,
    DirectoryRenamed = 8,
    FileDone = 9
}
