namespace Labrydor.Application.Events;

public interface IFileReadinessProbe
{
    Task<FileReadinessSnapshot?> TryGetSnapshotAsync(
        string path,
        bool requireExclusiveAccess,
        CancellationToken cancellationToken);
}
