using Labrydor.Application.Events;

namespace Labrydor.Infrastructure.Events;

public sealed class FilesystemFileReadinessProbe : IFileReadinessProbe
{
    public Task<FileReadinessSnapshot?> TryGetSnapshotAsync(
        string path,
        bool requireExclusiveAccess,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        FileInfo file = new(path);
        if (!file.Exists)
        {
            return Task.FromResult<FileReadinessSnapshot?>(null);
        }

        bool hasExclusiveAccess = !requireExclusiveAccess || CanOpenExclusively(path);

        file.Refresh();

        return Task.FromResult<FileReadinessSnapshot?>(
            new FileReadinessSnapshot(
                file.Length,
                new DateTimeOffset(file.CreationTimeUtc, TimeSpan.Zero),
                new DateTimeOffset(file.LastWriteTimeUtc, TimeSpan.Zero),
                hasExclusiveAccess));
    }

    private static bool CanOpenExclusively(string path)
    {
        try
        {
            using FileStream stream = new(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.None);
            return true;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }
}
