using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Monitoring.Polling;

public sealed class DirectorySnapshotDifferTests
{
    private static readonly DateTimeOffset Observed = new(2026, 8, 27, 10, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset WriteTime = new(2026, 8, 27, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void DetectsCreatedFile()
    {
        WatchId watchId = WatchId.New();
        DirectorySnapshot previous = Snapshot(watchId);
        DirectorySnapshot current = Snapshot(watchId, File(@"C:\w\a.txt", 10));

        RawFilesystemChange change = Assert.Single(DirectorySnapshotDiffer.Diff(watchId, previous, current, Observed));
        Assert.Equal(FilesystemEventKind.FileCreated, change.Kind);
        Assert.Equal(@"C:\w\a.txt", change.Path);
    }

    [Fact]
    public void DetectsDeletedFile()
    {
        WatchId watchId = WatchId.New();
        DirectorySnapshot previous = Snapshot(watchId, File(@"C:\w\a.txt", 10));
        DirectorySnapshot current = Snapshot(watchId);

        RawFilesystemChange change = Assert.Single(DirectorySnapshotDiffer.Diff(watchId, previous, current, Observed));
        Assert.Equal(FilesystemEventKind.FileDeleted, change.Kind);
        Assert.Equal(@"C:\w\a.txt", change.Path);
    }

    [Fact]
    public void DetectsModifiedFileByLengthOrWriteTime()
    {
        WatchId watchId = WatchId.New();
        DirectorySnapshot previous = Snapshot(watchId, File(@"C:\w\a.txt", 10));
        DirectorySnapshot current = Snapshot(watchId, File(@"C:\w\a.txt", 20));

        RawFilesystemChange change = Assert.Single(DirectorySnapshotDiffer.Diff(watchId, previous, current, Observed));
        Assert.Equal(FilesystemEventKind.FileModified, change.Kind);
        Assert.Equal(@"C:\w\a.txt", change.Path);
    }

    [Fact]
    public void UnchangedSnapshotsProduceNoChanges()
    {
        WatchId watchId = WatchId.New();
        DirectorySnapshot previous = Snapshot(watchId, File(@"C:\w\a.txt", 10), Dir(@"C:\w\sub"));
        DirectorySnapshot current = Snapshot(watchId, File(@"C:\w\a.txt", 10), Dir(@"C:\w\sub"));

        Assert.Empty(DirectorySnapshotDiffer.Diff(watchId, previous, current, Observed));
    }

    [Fact]
    public void InfersRenameForUnambiguousMovedFile()
    {
        WatchId watchId = WatchId.New();
        DirectorySnapshot previous = Snapshot(watchId, File(@"C:\w\old.txt", 42));
        DirectorySnapshot current = Snapshot(watchId, File(@"C:\w\new.txt", 42));

        RawFilesystemChange change = Assert.Single(DirectorySnapshotDiffer.Diff(watchId, previous, current, Observed));
        Assert.Equal(FilesystemEventKind.FileRenamed, change.Kind);
        Assert.Equal(@"C:\w\new.txt", change.Path);
        Assert.Equal(@"C:\w\old.txt", change.PreviousPath);
    }

    [Fact]
    public void DoesNotInferRenameWhenIdentityIsAmbiguous()
    {
        // Two deleted and two created files share the same (length, write-time) identity, so a
        // rename cannot be attributed and the changes stay as create/delete pairs.
        WatchId watchId = WatchId.New();
        DirectorySnapshot previous = Snapshot(watchId, File(@"C:\w\old1.txt", 42), File(@"C:\w\old2.txt", 42));
        DirectorySnapshot current = Snapshot(watchId, File(@"C:\w\new1.txt", 42), File(@"C:\w\new2.txt", 42));

        IReadOnlyList<RawFilesystemChange> changes = DirectorySnapshotDiffer.Diff(watchId, previous, current, Observed);

        Assert.Equal(4, changes.Count);
        Assert.DoesNotContain(changes, change => change.Kind == FilesystemEventKind.FileRenamed);
        Assert.Equal(2, changes.Count(change => change.Kind == FilesystemEventKind.FileCreated));
        Assert.Equal(2, changes.Count(change => change.Kind == FilesystemEventKind.FileDeleted));
    }

    [Fact]
    public void DetectsDirectoryCreateAndDeleteButNotModified()
    {
        WatchId watchId = WatchId.New();
        DirectorySnapshot previous = Snapshot(watchId, Dir(@"C:\w\gone"));
        DirectorySnapshot current = Snapshot(watchId, Dir(@"C:\w\added"));

        IReadOnlyList<RawFilesystemChange> changes = DirectorySnapshotDiffer.Diff(watchId, previous, current, Observed);

        Assert.Equal(2, changes.Count);
        Assert.Contains(changes, c => c.Kind == FilesystemEventKind.DirectoryCreated && c.Path == @"C:\w\added");
        Assert.Contains(changes, c => c.Kind == FilesystemEventKind.DirectoryDeleted && c.Path == @"C:\w\gone");
    }

    [Fact]
    public void IgnoresDirectoryWriteTimeChurn()
    {
        WatchId watchId = WatchId.New();
        DirectorySnapshot previous = Snapshot(watchId, new DirectorySnapshotEntry(@"C:\w\sub", true, 0, WriteTime));
        DirectorySnapshot current = Snapshot(watchId, new DirectorySnapshotEntry(@"C:\w\sub", true, 0, WriteTime.AddMinutes(5)));

        Assert.Empty(DirectorySnapshotDiffer.Diff(watchId, previous, current, Observed));
    }

    private static DirectorySnapshot Snapshot(WatchId watchId, params DirectorySnapshotEntry[] entries)
        => DirectorySnapshot.Create(watchId, Observed, entries);

    private static DirectorySnapshotEntry File(string path, long length)
        => new(path, IsDirectory: false, length, WriteTime);

    private static DirectorySnapshotEntry Dir(string path)
        => new(path, IsDirectory: true, 0, WriteTime);
}
