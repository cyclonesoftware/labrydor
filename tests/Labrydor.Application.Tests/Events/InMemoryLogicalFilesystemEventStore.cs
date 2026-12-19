using Labrydor.Application.Events;
using Labrydor.Application.History;
using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Events;

internal sealed class InMemoryLogicalFilesystemEventStore : ILogicalFilesystemEventStore
{
    public Dictionary<LogicalFilesystemEventId, LogicalFilesystemEvent> Events { get; } = new();

    public Dictionary<LogicalFilesystemEventId, List<FilesystemEventId>> SourceRawEventIds { get; } = new();

    public async Task SaveCorrelationAsync(LogicalFilesystemEvent logicalEvent, FilesystemEventId rawEventId,
        DateTimeOffset recordedAtUtc, CancellationToken cancellationToken)
    {
        LogicalFilesystemEvent? associated = await GetBySourceRawEventIdAsync(rawEventId, cancellationToken);
        if (associated is null)
        {
            await UpsertAsync(logicalEvent, cancellationToken);
        }
        await AddSourceRawEventAsync(associated?.Id ?? logicalEvent.Id, rawEventId, recordedAtUtc, cancellationToken);
    }

    public Task UpsertAsync(
        LogicalFilesystemEvent logicalEvent,
        CancellationToken cancellationToken)
    {
        Events[logicalEvent.Id] = logicalEvent;
        return Task.CompletedTask;
    }

    public Task<LogicalFilesystemEvent?> GetAsync(
        LogicalFilesystemEventId eventId,
        CancellationToken cancellationToken)
    {
        Events.TryGetValue(eventId, out LogicalFilesystemEvent? logicalEvent);
        return Task.FromResult(logicalEvent);
    }

    public Task<LogicalFilesystemEvent?> GetPendingByCorrelationKeyAsync(
        WatchId watchId,
        string correlationKey,
        CancellationToken cancellationToken)
    {
        LogicalFilesystemEvent? logicalEvent = Events.Values
            .Where(e => e.WatchId == watchId
                && e.CorrelationKey == correlationKey
                && e.Status == LogicalFilesystemEventStatus.Pending)
            .OrderByDescending(e => e.ReadyAtUtc)
            .FirstOrDefault();

        return Task.FromResult(logicalEvent);
    }

    public Task<IReadOnlyList<LogicalFilesystemEvent>> GetPendingReadyCandidatesAsync(
        DateTimeOffset dueAtUtc,
        int limit,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<LogicalFilesystemEvent> logicalEvents = Events.Values
            .Where(e => e.Status == LogicalFilesystemEventStatus.Pending && e.ReadyAtUtc <= dueAtUtc)
            .OrderBy(e => e.ReadyAtUtc)
            .Take(limit)
            .ToList();

        return Task.FromResult(logicalEvents);
    }

    public Task MarkReadyAsync(
        LogicalFilesystemEventId eventId,
        DateTimeOffset readyAtUtc,
        CancellationToken cancellationToken)
    {
        Events[eventId] = Events[eventId] with
        {
            Status = LogicalFilesystemEventStatus.Ready,
            ReadyAtUtc = readyAtUtc,
            ReadinessLastError = null
        };
        return Task.CompletedTask;
    }

    public Task MarkFailedAsync(
        LogicalFilesystemEventId eventId,
        string error,
        CancellationToken cancellationToken)
    {
        Events[eventId] = Events[eventId] with
        {
            Status = LogicalFilesystemEventStatus.Failed,
            ReadinessLastError = error
        };
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<LogicalFilesystemEvent>> GetReadyForDispatchAsync(
        int limit,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<LogicalFilesystemEvent> logicalEvents = Events.Values
            .Where(e => e.Status == LogicalFilesystemEventStatus.Ready)
            .OrderBy(e => e.ObservedAtUtc)
            .Take(limit)
            .ToList();

        return Task.FromResult(logicalEvents);
    }

    public Task MarkDispatchedAsync(
        LogicalFilesystemEventId eventId,
        CancellationToken cancellationToken)
    {
        Events[eventId] = Events[eventId] with { Status = LogicalFilesystemEventStatus.Dispatched };
        return Task.CompletedTask;
    }

    public Task MarkFilteredAsync(
        LogicalFilesystemEventId eventId,
        string reason,
        CancellationToken cancellationToken)
    {
        Events[eventId] = Events[eventId] with
        {
            Status = LogicalFilesystemEventStatus.Filtered,
            ReadinessLastError = reason
        };
        return Task.CompletedTask;
    }

    public Task AddSourceRawEventAsync(
        LogicalFilesystemEventId logicalEventId,
        FilesystemEventId rawEventId,
        DateTimeOffset recordedAtUtc,
        CancellationToken cancellationToken)
    {
        if (!SourceRawEventIds.TryGetValue(logicalEventId, out List<FilesystemEventId>? sourceIds))
        {
            sourceIds = new List<FilesystemEventId>();
            SourceRawEventIds.Add(logicalEventId, sourceIds);
        }

        if (!sourceIds.Contains(rawEventId))
        {
            sourceIds.Add(rawEventId);
        }

        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<FilesystemEventId>> GetSourceRawEventIdsAsync(
        LogicalFilesystemEventId logicalEventId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<FilesystemEventId> rawEventIds = SourceRawEventIds.TryGetValue(logicalEventId, out List<FilesystemEventId>? sourceIds)
            ? sourceIds.ToList()
            : Array.Empty<FilesystemEventId>();

        return Task.FromResult(rawEventIds);
    }

    public Task<IReadOnlyList<LogicalFilesystemEvent>> GetRecentAsync(
        int limit,
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<LogicalFilesystemEvent>>(
            Events.Values.OrderByDescending(e => e.ObservedAtUtc).Take(limit).ToList());

    public Task<HistoryPage<LogicalFilesystemEvent>> QueryAsync(
        LogicalEventHistoryQuery query,
        CancellationToken cancellationToken)
    {
        IEnumerable<LogicalFilesystemEvent> filtered = Events.Values;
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
        List<LogicalFilesystemEvent> items = filtered
            .OrderByDescending(e => e.ObservedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize + 1)
            .ToList();
        bool hasMore = items.Count > pageSize;
        if (hasMore)
        {
            items.RemoveAt(items.Count - 1);
        }

        return Task.FromResult(new HistoryPage<LogicalFilesystemEvent>(items, page, pageSize, hasMore));
    }

    public Task<LogicalFilesystemEvent?> GetBySourceRawEventIdAsync(
        FilesystemEventId rawEventId,
        CancellationToken cancellationToken)
    {
        foreach (KeyValuePair<LogicalFilesystemEventId, List<FilesystemEventId>> pair in SourceRawEventIds)
        {
            if (pair.Value.Contains(rawEventId) && Events.TryGetValue(pair.Key, out LogicalFilesystemEvent? logicalEvent))
            {
                return Task.FromResult<LogicalFilesystemEvent?>(logicalEvent);
            }
        }

        return Task.FromResult(Events.Values.FirstOrDefault(e => e.RawEventId == rawEventId));
    }
}
