using Labrydor.Domain.Events;

namespace Labrydor.Application.Events;

public interface IFilesystemEventStore
{
    Task InitializeAsync(CancellationToken cancellationToken);

    Task<DurableFilesystemEvent> EnqueueAsync(
        NewFilesystemEvent filesystemEvent,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<DurableFilesystemEvent>> GetPendingAsync(
        int limit,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<DurableFilesystemEvent>> ClaimPendingAsync(
        int limit,
        CancellationToken cancellationToken);

    Task MarkProcessedAsync(
        FilesystemEventId eventId,
        CancellationToken cancellationToken);

    Task MarkFailedAsync(
        FilesystemEventId eventId,
        string error,
        CancellationToken cancellationToken);

    Task<FilesystemEventStoreSummary> GetSummaryAsync(CancellationToken cancellationToken);
}
