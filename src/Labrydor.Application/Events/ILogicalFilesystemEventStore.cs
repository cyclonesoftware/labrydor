using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Events;

public interface ILogicalFilesystemEventStore
{
    /// <summary>
    /// Atomically persists correlation, its raw source, and raw acknowledgement. Replaying an
    /// already-associated source must not modify or create a logical event, even after dispatch.
    /// </summary>
    Task SaveCorrelationAsync(LogicalFilesystemEvent logicalEvent, FilesystemEventId rawEventId,
        DateTimeOffset recordedAtUtc, CancellationToken cancellationToken);

    Task UpsertAsync(
        LogicalFilesystemEvent logicalEvent,
        CancellationToken cancellationToken);

    Task<LogicalFilesystemEvent?> GetAsync(
        LogicalFilesystemEventId eventId,
        CancellationToken cancellationToken);

    Task<LogicalFilesystemEvent?> GetPendingByCorrelationKeyAsync(
        WatchId watchId,
        string correlationKey,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<LogicalFilesystemEvent>> GetPendingReadyCandidatesAsync(
        DateTimeOffset dueAtUtc,
        int limit,
        CancellationToken cancellationToken);

    Task MarkReadyAsync(
        LogicalFilesystemEventId eventId,
        DateTimeOffset readyAtUtc,
        CancellationToken cancellationToken);

    /// <summary>Returns ready logical events awaiting dispatch into a workflow, oldest first.</summary>
    Task<IReadOnlyList<LogicalFilesystemEvent>> GetReadyForDispatchAsync(
        int limit,
        CancellationToken cancellationToken);

    /// <summary>Marks a logical event as handed off to a workflow execution.</summary>
    Task MarkDispatchedAsync(
        LogicalFilesystemEventId eventId,
        CancellationToken cancellationToken);

    /// <summary>Marks a logical event as excluded by watch filters, recording the reason.</summary>
    Task MarkFilteredAsync(
        LogicalFilesystemEventId eventId,
        string reason,
        CancellationToken cancellationToken);

    Task MarkFailedAsync(
        LogicalFilesystemEventId eventId,
        string error,
        CancellationToken cancellationToken);

    Task AddSourceRawEventAsync(
        LogicalFilesystemEventId logicalEventId,
        FilesystemEventId rawEventId,
        DateTimeOffset recordedAtUtc,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<FilesystemEventId>> GetSourceRawEventIdsAsync(
        LogicalFilesystemEventId logicalEventId,
        CancellationToken cancellationToken);

    /// <summary>Returns the most recently observed logical events, newest first, for local history.</summary>
    Task<IReadOnlyList<LogicalFilesystemEvent>> GetRecentAsync(
        int limit,
        CancellationToken cancellationToken);

    Task<History.HistoryPage<LogicalFilesystemEvent>> QueryAsync(
        History.LogicalEventHistoryQuery query,
        CancellationToken cancellationToken);

    /// <summary>Finds the logical event that recorded <paramref name="rawEventId"/> as a source, if any.</summary>
    Task<LogicalFilesystemEvent?> GetBySourceRawEventIdAsync(
        FilesystemEventId rawEventId,
        CancellationToken cancellationToken);
}
