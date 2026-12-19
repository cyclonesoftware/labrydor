using Labrydor.Application.Events;
using Labrydor.Domain.Events;

namespace Labrydor.Application.History;

/// <summary>Read-only local event history, including traces from a raw event to its logical event.</summary>
public interface IEventHistoryReader
{
    Task<IReadOnlyList<DurableFilesystemEvent>> GetRecentRawEventsAsync(int limit, CancellationToken cancellationToken);

    Task<IReadOnlyList<LogicalFilesystemEvent>> GetRecentLogicalEventsAsync(int limit, CancellationToken cancellationToken);

    Task<HistoryPage<DurableFilesystemEvent>> QueryRawEventsAsync(RawEventHistoryQuery query, CancellationToken cancellationToken);

    Task<HistoryPage<LogicalFilesystemEvent>> QueryLogicalEventsAsync(LogicalEventHistoryQuery query, CancellationToken cancellationToken);

    Task<EventTrace?> TraceRawEventAsync(FilesystemEventId rawEventId, CancellationToken cancellationToken);

    Task<EventTrace?> TraceLogicalEventAsync(LogicalFilesystemEventId logicalEventId, CancellationToken cancellationToken);
}
