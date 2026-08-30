using Labrydor.Application.Events;
using Labrydor.Domain.Events;

namespace Labrydor.Application.Tests.Events;

internal sealed class InMemoryFilesystemEventStore : IFilesystemEventStore
{
    public List<DurableFilesystemEvent> Events { get; } = new();

    public Task InitializeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<DurableFilesystemEvent> EnqueueAsync(NewFilesystemEvent filesystemEvent, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task<IReadOnlyList<DurableFilesystemEvent>> GetPendingAsync(int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<DurableFilesystemEvent>>(
            Events.Where(e => e.Status == DurableFilesystemEventStatus.Pending).Take(limit).ToList());

    public Task<IReadOnlyList<DurableFilesystemEvent>> ClaimPendingAsync(int limit, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    public Task MarkProcessedAsync(FilesystemEventId eventId, CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task MarkFailedAsync(FilesystemEventId eventId, string error, CancellationToken cancellationToken)
        => Task.CompletedTask;

    public Task<FilesystemEventStoreSummary> GetSummaryAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult(new FilesystemEventStoreSummary(
            Events.Count(e => e.Status == DurableFilesystemEventStatus.Pending),
            Events.Count(e => e.Status == DurableFilesystemEventStatus.Processing),
            Events.Count(e => e.Status == DurableFilesystemEventStatus.Processed),
            Events.Count(e => e.Status == DurableFilesystemEventStatus.Failed)));
    }

    public Task<DurableFilesystemEvent?> GetAsync(FilesystemEventId eventId, CancellationToken cancellationToken)
        => Task.FromResult(Events.FirstOrDefault(e => e.Id == eventId));

    public Task<IReadOnlyList<DurableFilesystemEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<DurableFilesystemEvent>>(
            Events.OrderByDescending(e => e.Sequence).Take(limit).ToList());

    public void Seed(params DurableFilesystemEvent[] events) => Events.AddRange(events);
}
