using Labrydor.Application.Events;
using Labrydor.Application.Time;
using Labrydor.Application.Retention;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Events;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Retention;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Events;

public sealed class RawEventRecoveryTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
    private string Database => Path.Combine(_directory, "agent.db");
    private readonly Clock _clock = new();
    private readonly CancellationToken _ct = CancellationToken.None;

    [Fact]
    public void DatabaseOwnershipRejectsSecondWriterAndReleasesOnDispose()
    {
        using (AgentDatabaseOwnership first = AgentDatabaseOwnership.Acquire(Database))
        {
            Assert.Throws<InvalidOperationException>(() => AgentDatabaseOwnership.Acquire(Database));
        }
        using AgentDatabaseOwnership replacement = AgentDatabaseOwnership.Acquire(Database);
    }

    [Fact]
    public async Task ReclaimPreservesOrderAndDoesNotTouchTerminalRows()
    {
        using AgentDatabaseOwnership owner = AgentDatabaseOwnership.Acquire(Database);
        SqliteFilesystemEventStore store = await Store();
        DurableFilesystemEvent first = await Enqueue(store, "first");
        DurableFilesystemEvent second = await Enqueue(store, "second");
        DurableFilesystemEvent failed = await Enqueue(store, "failed");
        DurableFilesystemEvent done = await Enqueue(store, "done");
        await store.MarkFailedAsync(failed.Id, "expected failure", _ct);
        await store.MarkProcessedAsync(done.Id, _ct);
        await store.ClaimPendingAsync(10, _ct);
        store = await Store();
        Assert.Equal(2, await store.RecoverProcessingAsync(_ct));
        Assert.Equal(0, await store.RecoverProcessingAsync(_ct));
        var claimed = await store.ClaimPendingAsync(10, _ct);
        Assert.Equal(new[] { first.Id, second.Id }, claimed.OrderBy(e => e.Sequence).Select(e => e.Id));
        Assert.All(claimed, e => Assert.Equal(2, e.Attempts));
        Assert.Equal(DurableFilesystemEventStatus.Failed, (await store.GetAsync(failed.Id, _ct))!.Status);
        Assert.Equal(DurableFilesystemEventStatus.Processed, (await store.GetAsync(done.Id, _ct))!.Status);
    }

    [Theory]
    [InlineData("logical_filesystem_events", "INSERT")]
    [InlineData("logical_filesystem_event_sources", "INSERT")]
    [InlineData("filesystem_events", "UPDATE")]
    public async Task CorrelationFailureRollsBackAllThreeRecordsThenRecovers(string table, string operation)
    {
        SqliteFilesystemEventStore raw = await Store();
        DurableFilesystemEvent input = await Enqueue(raw, "event");
        input = (await raw.ClaimPendingAsync(1, _ct)).Single();
        SqliteLogicalFilesystemEventStore logical = new(Database);
        FilesystemEventCorrelationHandler handler = Handler(logical);
        await ExecuteSql($"CREATE TRIGGER fail_correlation BEFORE {operation} ON {table} BEGIN SELECT RAISE(ABORT, 'injected'); END;");
        await Assert.ThrowsAsync<SqliteException>(() => handler.HandleAsync(input, _ct));
        Assert.Empty(await logical.GetRecentAsync(10, _ct));
        Assert.Equal(DurableFilesystemEventStatus.Processing, (await raw.GetAsync(input.Id, _ct))!.Status);
        await ExecuteSql("DROP TRIGGER fail_correlation;");
        Assert.Equal(1, await raw.RecoverProcessingAsync(_ct));
        await new FilesystemEventQueueProcessor(raw, handler).ProcessNextBatchAsync(10, _ct);
        LogicalFilesystemEvent saved = Assert.Single(await logical.GetRecentAsync(10, _ct));
        Assert.Equal(new[] { input.Id }, await logical.GetSourceRawEventIdsAsync(saved.Id, _ct));
        Assert.Equal(DurableFilesystemEventStatus.Processed, (await raw.GetAsync(input.Id, _ct))!.Status);
    }

    [Theory]
    [InlineData(LogicalFilesystemEventStatus.Pending)]
    [InlineData(LogicalFilesystemEventStatus.Ready)]
    [InlineData(LogicalFilesystemEventStatus.Dispatched)]
    [InlineData(LogicalFilesystemEventStatus.Filtered)]
    public async Task ReplayedAcknowledgedSourceNeverResetsLogicalState(LogicalFilesystemEventStatus status)
    {
        SqliteFilesystemEventStore raw = await Store();
        DurableFilesystemEvent input = await Enqueue(raw, "event");
        SqliteLogicalFilesystemEventStore logical = new(Database);
        FilesystemEventCorrelationHandler handler = Handler(logical);
        await handler.HandleAsync(input, _ct);
        LogicalFilesystemEvent saved = Assert.Single(await logical.GetRecentAsync(10, _ct));
        saved = saved with { Status = status };
        await logical.UpsertAsync(saved, _ct);
        await handler.HandleAsync(input, _ct);
        await handler.HandleAsync(input, _ct);
        Assert.Equal(saved, Assert.Single(await logical.GetRecentAsync(10, _ct)));
        Assert.Single(await logical.GetSourceRawEventIdsAsync(saved.Id, _ct));
    }

    [Fact]
    public async Task LegacyUnlinkedCorrelationIsAcknowledgedWithoutRecreatingOrChangingIt()
    {
        SqliteFilesystemEventStore raw = await Store();
        DurableFilesystemEvent input = await Enqueue(raw, "legacy");
        await raw.ClaimPendingAsync(1, _ct);
        SqliteLogicalFilesystemEventStore logical = new(Database);
        LogicalFilesystemEvent saved = new(LogicalFilesystemEventId.New(), input.Id, input.WatchId,
            input.Kind, input.Path, null, input.ObservedAtUtc, input.ObservedAtUtc,
            LogicalFilesystemEventStatus.Filtered, input.Path);
        await logical.UpsertAsync(saved, _ct); // Legacy crash between upsert and source association.
        await new SqliteHistoryRetentionStore(Database).PruneBatchAsync(_clock.UtcNow.AddYears(2),
            new DataRetentionOptions(), _ct);
        Assert.NotNull(await logical.GetAsync(saved.Id, _ct));
        await raw.RecoverProcessingAsync(_ct);
        await new FilesystemEventQueueProcessor(raw, Handler(logical)).ProcessNextBatchAsync(10, _ct);
        Assert.Equal(saved, Assert.Single(await logical.GetRecentAsync(10, _ct)));
        Assert.Equal(new[] { input.Id }, await logical.GetSourceRawEventIdsAsync(saved.Id, _ct));
        Assert.Equal(DurableFilesystemEventStatus.Processed, (await raw.GetAsync(input.Id, _ct))!.Status);
    }

    [Fact]
    public async Task ConflictingLegacyAssociationsFailVisiblyInsteadOfGuessing()
    {
        SqliteFilesystemEventStore raw = await Store();
        DurableFilesystemEvent input = await Enqueue(raw, "conflict");
        SqliteLogicalFilesystemEventStore logical = new(Database);
        LogicalFilesystemEvent first = new(LogicalFilesystemEventId.New(), input.Id, input.WatchId,
            input.Kind, input.Path, null, input.ObservedAtUtc, input.ObservedAtUtc,
            LogicalFilesystemEventStatus.Pending, input.Path);
        await logical.UpsertAsync(first, _ct);
        await logical.UpsertAsync(first with { Id = LogicalFilesystemEventId.New() }, _ct);
        var result = await new FilesystemEventQueueProcessor(raw, Handler(logical)).ProcessNextBatchAsync(10, _ct);
        Assert.Equal(1, result.FailedCount);
        DurableFilesystemEvent failed = (await raw.GetAsync(input.Id, _ct))!;
        Assert.Equal(DurableFilesystemEventStatus.Failed, failed.Status);
        Assert.Contains("conflicting logical associations", failed.LastError, StringComparison.Ordinal);
        Assert.Equal(2, (await logical.GetRecentAsync(10, _ct)).Count);
    }

    [Fact]
    public async Task ReplayingCoalescedSourceCannotRecreateEarlierInputAfterDispatch()
    {
        SqliteFilesystemEventStore raw = await Store();
        DurableFilesystemEvent first = await Enqueue(raw, "same");
        DurableFilesystemEvent second = await raw.EnqueueAsync(new NewFilesystemEvent(first.WatchId,
            first.Kind, first.Path, null, _clock.UtcNow), _ct);
        SqliteLogicalFilesystemEventStore logical = new(Database);
        FilesystemEventCorrelationHandler handler = Handler(logical);
        await handler.HandleAsync(first, _ct);
        await handler.HandleAsync(second, _ct);
        LogicalFilesystemEvent saved = Assert.Single(await logical.GetRecentAsync(10, _ct));
        Assert.Equal(second.Id, saved.RawEventId);
        await logical.MarkDispatchedAsync(saved.Id, _ct);
        await handler.HandleAsync(first, _ct);
        Assert.Equal(LogicalFilesystemEventStatus.Dispatched, Assert.Single(await logical.GetRecentAsync(10, _ct)).Status);
        Assert.Equal(2, (await logical.GetSourceRawEventIdsAsync(saved.Id, _ct)).Count);
    }

    [Fact]
    public async Task CancellationMidBatchLeavesRemainderRecoverableWithoutDuplicatingFirstInput()
    {
        SqliteFilesystemEventStore raw = await Store();
        await Enqueue(raw, "first");
        await Enqueue(raw, "second");
        using CancellationTokenSource cancellation = new();
        SqliteLogicalFilesystemEventStore logical = new(Database);
        CancelAfterFirst handler = new(Handler(logical), cancellation);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new FilesystemEventQueueProcessor(raw, handler).ProcessNextBatchAsync(10, cancellation.Token));
        Assert.Equal(1, (await raw.GetSummaryAsync(_ct)).ProcessingCount);
        Assert.Equal(1, await raw.RecoverProcessingAsync(_ct));
        await new FilesystemEventQueueProcessor(raw, Handler(logical)).ProcessNextBatchAsync(10, _ct);
        Assert.Equal(2, (await raw.GetSummaryAsync(_ct)).ProcessedCount);
        Assert.Equal(2, (await logical.GetRecentAsync(10, _ct)).Count);
    }

    private async Task<SqliteFilesystemEventStore> Store()
    {
        SqliteFilesystemEventStore store = new(Database, _clock);
        await store.InitializeAsync(_ct);
        return store;
    }

    private Task<DurableFilesystemEvent> Enqueue(SqliteFilesystemEventStore store, string path)
        => store.EnqueueAsync(new NewFilesystemEvent(WatchId.New(), FilesystemEventKind.FileDeleted,
            Path.Combine(_directory, path), null, _clock.UtcNow), _ct);

    private FilesystemEventCorrelationHandler Handler(SqliteLogicalFilesystemEventStore store)
        => new(store, _clock, new EventCorrelationOptions(), new FileReadinessOptions());

    private async Task ExecuteSql(string sql)
    {
        await using SqliteConnection connection = SqliteLocalDatabase.OpenConnection(Database);
        await connection.OpenAsync(_ct);
        await using SqliteCommand command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(_ct);
    }

    private sealed class Clock : IClock { public DateTimeOffset UtcNow => DateTimeOffset.UtcNow; }
    private sealed class CancelAfterFirst(FilesystemEventCorrelationHandler handler, CancellationTokenSource cancellation) : IFilesystemEventHandler
    {
        public async Task HandleAsync(DurableFilesystemEvent input, CancellationToken token)
        {
            await handler.HandleAsync(input, token);
            cancellation.Cancel();
        }
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(_directory)) { Directory.Delete(_directory, true); }
    }
}
