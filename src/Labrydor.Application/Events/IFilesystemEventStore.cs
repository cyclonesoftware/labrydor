using Labrydor.Domain.Events;

namespace Labrydor.Application.Events;

public interface IFilesystemEventStore
{
    Task InitializeAsync(CancellationToken cancellationToken);

    /// <summary>Requeues abandoned claims. Call once at startup under exclusive database ownership.</summary>
    Task<int> RecoverProcessingAsync(CancellationToken cancellationToken);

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

    Task<DurableFilesystemEvent?> GetAsync(
        FilesystemEventId eventId,
        CancellationToken cancellationToken);

    /// <summary>Returns the most recently recorded raw events, newest first, for local history.</summary>
    Task<IReadOnlyList<DurableFilesystemEvent>> GetRecentAsync(
        int limit,
        CancellationToken cancellationToken);

    Task<History.HistoryPage<DurableFilesystemEvent>> QueryAsync(
        History.RawEventHistoryQuery query,
        CancellationToken cancellationToken);
}
