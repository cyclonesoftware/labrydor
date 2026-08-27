namespace Labrydor.Application.Events;

public interface ILogicalFilesystemEventStore
{
    Task UpsertAsync(
        LogicalFilesystemEvent logicalEvent,
        CancellationToken cancellationToken);

    Task<LogicalFilesystemEvent?> GetAsync(
        LogicalFilesystemEventId eventId,
        CancellationToken cancellationToken);
}
