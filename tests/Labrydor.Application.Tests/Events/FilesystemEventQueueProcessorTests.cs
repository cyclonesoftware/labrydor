using Labrydor.Application.Events;
using Labrydor.Application.History;
using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Events;

public sealed class FilesystemEventQueueProcessorTests
{
    [Fact]
    public async Task ProcessNextBatchMarksHandledEventsProcessed()
    {
        FakeFilesystemEventStore store = new();
        DurableFilesystemEvent filesystemEvent = CreateEvent(DurableFilesystemEventStatus.Pending);
        store.PendingEvents.Add(filesystemEvent);
        FilesystemEventQueueProcessor processor = new(store, new RecordingHandler());

        FilesystemEventProcessingResult result = await processor.ProcessNextBatchAsync(10, CancellationToken.None);

        Assert.Equal(1, result.ClaimedCount);
        Assert.Equal(1, result.ProcessedCount);
        Assert.Equal(0, result.FailedCount);
        Assert.Contains(filesystemEvent.Id, store.ProcessedEvents);
        Assert.Empty(store.FailedEvents);
    }

    [Fact]
    public async Task ProcessNextBatchMarksHandlerFailuresFailed()
    {
        FakeFilesystemEventStore store = new();
        DurableFilesystemEvent filesystemEvent = CreateEvent(DurableFilesystemEventStatus.Pending);
        store.PendingEvents.Add(filesystemEvent);
        FilesystemEventQueueProcessor processor = new(store, new ThrowingHandler());

        FilesystemEventProcessingResult result = await processor.ProcessNextBatchAsync(10, CancellationToken.None);

        Assert.Equal(1, result.ClaimedCount);
        Assert.Equal(0, result.ProcessedCount);
        Assert.Equal(1, result.FailedCount);
        Assert.Empty(store.ProcessedEvents);
        Assert.Contains(filesystemEvent.Id, store.FailedEvents.Keys);
    }

    private static DurableFilesystemEvent CreateEvent(DurableFilesystemEventStatus status)
    {
        DateTimeOffset now = new(2026, 8, 25, 17, 0, 0, TimeSpan.Zero);

        return new DurableFilesystemEvent(
            1,
            FilesystemEventId.New(),
            WatchId.New(),
            FilesystemEventKind.FileCreated,
            @"C:\Incoming\order.csv",
            null,
            now,
            now,
            status,
            0,
            null);
    }

    private sealed class RecordingHandler : IFilesystemEventHandler
    {
        public Task HandleAsync(
            DurableFilesystemEvent filesystemEvent,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(filesystemEvent);
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingHandler : IFilesystemEventHandler
    {
        public Task HandleAsync(
            DurableFilesystemEvent filesystemEvent,
            CancellationToken cancellationToken)
        {
            throw new InvalidOperationException($"Cannot process {filesystemEvent.Id}.");
        }
    }

    private sealed class FakeFilesystemEventStore : IFilesystemEventStore
    {
        public Task<int> RecoverProcessingAsync(CancellationToken cancellationToken) => Task.FromResult(0);

        public List<DurableFilesystemEvent> PendingEvents { get; } = new();

        public List<FilesystemEventId> ProcessedEvents { get; } = new();

        public Dictionary<FilesystemEventId, string> FailedEvents { get; } = new();

        public Task InitializeAsync(CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<DurableFilesystemEvent> EnqueueAsync(
            NewFilesystemEvent filesystemEvent,
            CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<DurableFilesystemEvent>> GetPendingAsync(
            int limit,
            CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<DurableFilesystemEvent>>(PendingEvents.Take(limit).ToList());

        public Task<IReadOnlyList<DurableFilesystemEvent>> ClaimPendingAsync(
            int limit,
            CancellationToken cancellationToken)
        {
            IReadOnlyList<DurableFilesystemEvent> claimedEvents = PendingEvents.Take(limit).ToList();
            PendingEvents.RemoveRange(0, claimedEvents.Count);
            return Task.FromResult(claimedEvents);
        }

        public Task MarkProcessedAsync(
            FilesystemEventId eventId,
            CancellationToken cancellationToken)
        {
            ProcessedEvents.Add(eventId);
            return Task.CompletedTask;
        }

        public Task MarkFailedAsync(
            FilesystemEventId eventId,
            string error,
            CancellationToken cancellationToken)
        {
            FailedEvents.Add(eventId, error);
            return Task.CompletedTask;
        }

        public Task<FilesystemEventStoreSummary> GetSummaryAsync(CancellationToken cancellationToken)
            => Task.FromResult(new FilesystemEventStoreSummary(PendingEvents.Count, 0, ProcessedEvents.Count, FailedEvents.Count));

        public Task<DurableFilesystemEvent?> GetAsync(FilesystemEventId eventId, CancellationToken cancellationToken)
            => Task.FromResult(PendingEvents.FirstOrDefault(e => e.Id == eventId));

        public Task<IReadOnlyList<DurableFilesystemEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<DurableFilesystemEvent>>(PendingEvents.TakeLast(limit).Reverse().ToList());

        public Task<HistoryPage<DurableFilesystemEvent>> QueryAsync(
            RawEventHistoryQuery query,
            CancellationToken cancellationToken)
            => Task.FromResult(new HistoryPage<DurableFilesystemEvent>(PendingEvents.Take(query.PageSize).ToList(), 1, query.PageSize, false));
    }
}
