using Labrydor.Application.Events;
using Labrydor.Application.Time;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Events;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Events;

public sealed class SqliteFilesystemEventStoreTests : IDisposable
{
    private readonly string _databasePath;
    private readonly FakeClock _clock = new(new DateTimeOffset(2026, 8, 25, 16, 0, 0, TimeSpan.Zero));

    public SqliteFilesystemEventStoreTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent-events.db");
    }

    [Fact]
    public async Task EnqueueStoresPendingEvent()
    {
        SqliteFilesystemEventStore store = CreateStore();
        await store.InitializeAsync(CancellationToken.None);

        WatchId watchId = WatchId.New();

        DurableFilesystemEvent stored = await store.EnqueueAsync(
            new NewFilesystemEvent(
                watchId,
                FilesystemEventKind.FileCreated,
                @"C:\Incoming\order.csv",
                null,
                _clock.UtcNow),
            CancellationToken.None);

        IReadOnlyList<DurableFilesystemEvent> pending = await store.GetPendingAsync(10, CancellationToken.None);
        FilesystemEventStoreSummary summary = await store.GetSummaryAsync(CancellationToken.None);

        Assert.Equal(1, stored.Sequence);
        Assert.Equal(watchId, stored.WatchId);
        Assert.Equal(DurableFilesystemEventStatus.Pending, stored.Status);
        Assert.Single(pending);
        Assert.Equal(stored.Id, pending[0].Id);
        Assert.Equal(1, summary.PendingCount);
    }

    [Fact]
    public async Task PendingEventsSurviveStoreRecreation()
    {
        SqliteFilesystemEventStore firstStore = CreateStore();
        await firstStore.InitializeAsync(CancellationToken.None);

        DurableFilesystemEvent stored = await firstStore.EnqueueAsync(
            new NewFilesystemEvent(
                WatchId.New(),
                FilesystemEventKind.FileModified,
                @"C:\Incoming\order.csv",
                null,
                _clock.UtcNow),
            CancellationToken.None);

        SqliteFilesystemEventStore secondStore = CreateStore();
        await secondStore.InitializeAsync(CancellationToken.None);

        IReadOnlyList<DurableFilesystemEvent> pending = await secondStore.GetPendingAsync(10, CancellationToken.None);

        Assert.Single(pending);
        Assert.Equal(stored.Id, pending[0].Id);
        Assert.Equal(stored.Sequence, pending[0].Sequence);
    }

    [Fact]
    public async Task MarkProcessedRemovesEventFromPendingQueue()
    {
        SqliteFilesystemEventStore store = CreateStore();
        await store.InitializeAsync(CancellationToken.None);

        DurableFilesystemEvent stored = await store.EnqueueAsync(
            new NewFilesystemEvent(
                WatchId.New(),
                FilesystemEventKind.FileDeleted,
                @"C:\Incoming\order.csv",
                null,
                _clock.UtcNow),
            CancellationToken.None);

        await store.MarkProcessedAsync(stored.Id, CancellationToken.None);

        IReadOnlyList<DurableFilesystemEvent> pending = await store.GetPendingAsync(10, CancellationToken.None);
        FilesystemEventStoreSummary summary = await store.GetSummaryAsync(CancellationToken.None);

        Assert.Empty(pending);
        Assert.Equal(0, summary.PendingCount);
        Assert.Equal(1, summary.ProcessedCount);
    }

    [Fact]
    public async Task ClaimPendingMarksEventsProcessingAndIncrementsAttempts()
    {
        SqliteFilesystemEventStore store = CreateStore();
        await store.InitializeAsync(CancellationToken.None);

        DurableFilesystemEvent first = await EnqueueAsync(store, FilesystemEventKind.FileCreated);
        DurableFilesystemEvent second = await EnqueueAsync(store, FilesystemEventKind.FileModified);

        IReadOnlyList<DurableFilesystemEvent> claimed = await store.ClaimPendingAsync(1, CancellationToken.None);
        IReadOnlyList<DurableFilesystemEvent> pending = await store.GetPendingAsync(10, CancellationToken.None);
        FilesystemEventStoreSummary summary = await store.GetSummaryAsync(CancellationToken.None);

        Assert.Single(claimed);
        Assert.Equal(first.Id, claimed[0].Id);
        Assert.Equal(DurableFilesystemEventStatus.Processing, claimed[0].Status);
        Assert.Equal(1, claimed[0].Attempts);
        Assert.Single(pending);
        Assert.Equal(second.Id, pending[0].Id);
        Assert.Equal(1, summary.PendingCount);
        Assert.Equal(1, summary.ProcessingCount);
    }

    [Fact]
    public async Task MarkFailedStoresFailureAndRemovesEventFromPendingQueue()
    {
        SqliteFilesystemEventStore store = CreateStore();
        await store.InitializeAsync(CancellationToken.None);

        DurableFilesystemEvent stored = await EnqueueAsync(store, FilesystemEventKind.FileCreated);
        IReadOnlyList<DurableFilesystemEvent> claimed = await store.ClaimPendingAsync(10, CancellationToken.None);

        await store.MarkFailedAsync(claimed[0].Id, "handler failed", CancellationToken.None);

        IReadOnlyList<DurableFilesystemEvent> pending = await store.GetPendingAsync(10, CancellationToken.None);
        FilesystemEventStoreSummary summary = await store.GetSummaryAsync(CancellationToken.None);

        Assert.Equal(stored.Id, claimed[0].Id);
        Assert.Empty(pending);
        Assert.Equal(0, summary.PendingCount);
        Assert.Equal(0, summary.ProcessingCount);
        Assert.Equal(1, summary.FailedCount);
    }

    [Fact]
    public async Task GetAsyncAndGetRecentReturnHistoryRows()
    {
        SqliteFilesystemEventStore store = CreateStore();
        await store.InitializeAsync(CancellationToken.None);

        DurableFilesystemEvent first = await EnqueueAsync(store, FilesystemEventKind.FileCreated);
        DurableFilesystemEvent second = await EnqueueAsync(store, FilesystemEventKind.FileModified);

        DurableFilesystemEvent? loaded = await store.GetAsync(first.Id, CancellationToken.None);
        IReadOnlyList<DurableFilesystemEvent> recent = await store.GetRecentAsync(10, CancellationToken.None);

        Assert.Equal(first.Id, loaded!.Id);
        Assert.Equal(new[] { second.Id, first.Id }, recent.Select(e => e.Id).ToArray());
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        string? directory = Path.GetDirectoryName(_databasePath);

        if (!string.IsNullOrWhiteSpace(directory) && Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    private SqliteFilesystemEventStore CreateStore()
        => new(_databasePath, _clock);

    private static Task<DurableFilesystemEvent> EnqueueAsync(
        SqliteFilesystemEventStore store,
        FilesystemEventKind kind)
    {
        return store.EnqueueAsync(
            new NewFilesystemEvent(
                WatchId.New(),
                kind,
                @"C:\Incoming\order.csv",
                null,
                new DateTimeOffset(2026, 8, 25, 16, 0, 0, TimeSpan.Zero)),
            CancellationToken.None);
    }

    private sealed class FakeClock : IClock
    {
        public FakeClock(DateTimeOffset utcNow)
        {
            UtcNow = utcNow;
        }

        public DateTimeOffset UtcNow { get; }
    }
}
