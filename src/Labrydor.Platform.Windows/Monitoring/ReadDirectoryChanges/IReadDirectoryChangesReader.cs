namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

public interface IReadDirectoryChangesReader : IAsyncDisposable
{
    ValueTask<ReadDirectoryChangesReadResult> ReadAsync(
        ReadDirectoryChangesReadRequest request,
        CancellationToken cancellationToken);
}
