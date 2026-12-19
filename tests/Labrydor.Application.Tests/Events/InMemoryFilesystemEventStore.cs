using Labrydor.Application.Events;
using Labrydor.Application.History;
using Labrydor.Domain.Events;

namespace Labrydor.Application.Tests.Events;

internal sealed class InMemoryFilesystemEventStore : IFilesystemEventStore
{
    public List<DurableFilesystemEvent> Events { get; } = new();

    public Task InitializeAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<int> RecoverProcessingAsync(CancellationToken cancellationToken) => Task.FromResult(0);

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

    public Task<HistoryPage<DurableFilesystemEvent>> QueryAsync(RawEventHistoryQuery query, CancellationToken cancellationToken)
    {
        IEnumerable<DurableFilesystemEvent> filtered = Events;
        if (query.WatchId is { } watchId)
        {
            filtered = filtered.Where(e => e.WatchId == watchId);
        }

        if (query.Status is { } status)
        {
            filtered = filtered.Where(e => e.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(query.PathContains))
        {
            filtered = filtered.Where(e => e.Path.Contains(query.PathContains, StringComparison.OrdinalIgnoreCase));
        }

        if (query.FromUtc is { } fromUtc)
        {
            filtered = filtered.Where(e => e.ObservedAtUtc >= fromUtc);
        }

        if (query.ToUtc is { } toUtc)
        {
            filtered = filtered.Where(e => e.ObservedAtUtc <= toUtc);
        }

        int page = Math.Max(1, query.Page);
        int pageSize = Math.Clamp(query.PageSize, 1, 500);
        List<DurableFilesystemEvent> items = filtered
            .OrderByDescending(e => e.Sequence)
            .Skip((page - 1) * pageSize)
            .Take(pageSize + 1)
            .ToList();
        bool hasMore = items.Count > pageSize;
        if (hasMore)
        {
            items.RemoveAt(items.Count - 1);
        }

        return Task.FromResult(new HistoryPage<DurableFilesystemEvent>(items, page, pageSize, hasMore));
    }

    public void Seed(params DurableFilesystemEvent[] events) => Events.AddRange(events);
}
