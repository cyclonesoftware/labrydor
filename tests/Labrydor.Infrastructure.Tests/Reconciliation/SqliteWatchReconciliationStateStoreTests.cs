using Labrydor.Application.Reconciliation;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Reconciliation;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Reconciliation;

public sealed class SqliteWatchReconciliationStateStoreTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly string _databasePath;

    public SqliteWatchReconciliationStateStoreTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _databasePath = Path.Combine(directory, "agent-reconciliation.db");
    }

    [Fact]
    public async Task RequestPersistsPendingStateThatSurvivesRestart()
    {
        await MigrateAsync();
        WatchId watchId = WatchId.New();

        await new SqliteWatchReconciliationStateStore(_databasePath)
            .RequestAsync(watchId, "USN journal wrapped", "Usn", Now, CancellationToken.None);

        // A fresh store instance models an Agent restart reading durable state.
        WatchReconciliationState? state = await new SqliteWatchReconciliationStateStore(_databasePath)
            .GetAsync(watchId, CancellationToken.None);

        Assert.Equal(ReconciliationStatus.Pending, state!.Status);
        Assert.Equal("USN journal wrapped", state.Reason);
        Assert.Equal("Usn", state.Provider);
        Assert.Equal(0, state.Attempts);
    }

    [Fact]
    public async Task RequestDoesNotResetAnInProgressReconciliation()
    {
        await MigrateAsync();
        SqliteWatchReconciliationStateStore store = new(_databasePath);
        WatchId watchId = WatchId.New();

        await store.RequestAsync(watchId, "first", null, Now, CancellationToken.None);
        await store.BeginAsync(watchId, Now.AddSeconds(1), CancellationToken.None);
        await store.RequestAsync(watchId, "second", null, Now.AddSeconds(2), CancellationToken.None);

        WatchReconciliationState? state = await store.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.InProgress, state!.Status);
        Assert.Equal("second", state.Reason);
        Assert.Equal(1, state.Attempts);
    }

    [Fact]
    public async Task BeginThenCompleteMarksWatchCompleted()
    {
        await MigrateAsync();
        SqliteWatchReconciliationStateStore store = new(_databasePath);
        WatchId watchId = WatchId.New();

        await store.RequestAsync(watchId, "lost", null, Now, CancellationToken.None);
        await store.BeginAsync(watchId, Now.AddSeconds(1), CancellationToken.None);
        await store.CompleteAsync(watchId, Now.AddSeconds(2), CancellationToken.None);

        WatchReconciliationState? state = await store.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.Completed, state!.Status);
        Assert.Equal(1, state.Attempts);
        Assert.Null(state.Reason);
    }

    [Fact]
    public async Task CompleteReturnsToPendingWhenANewRequestArrivedMidRun()
    {
        await MigrateAsync();
        SqliteWatchReconciliationStateStore store = new(_databasePath);
        WatchId watchId = WatchId.New();

        await store.RequestAsync(watchId, "first", null, Now, CancellationToken.None);
        await store.BeginAsync(watchId, Now.AddSeconds(1), CancellationToken.None);
        // A new continuity gap during the run: requested after the run began.
        await store.RequestAsync(watchId, "second", null, Now.AddSeconds(2), CancellationToken.None);
        await store.CompleteAsync(watchId, Now.AddSeconds(3), CancellationToken.None);

        WatchReconciliationState? state = await store.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.Pending, state!.Status);
        Assert.Equal("second", state.Reason);
    }

    [Fact]
    public async Task FailRecordsReasonAndKeepsWatchUnresolved()
    {
        await MigrateAsync();
        SqliteWatchReconciliationStateStore store = new(_databasePath);
        WatchId watchId = WatchId.New();

        await store.RequestAsync(watchId, "lost", null, Now, CancellationToken.None);
        await store.BeginAsync(watchId, Now.AddSeconds(1), CancellationToken.None);
        await store.FailAsync(watchId, "Watch root is not available", Now.AddSeconds(2), CancellationToken.None);

        WatchReconciliationState? state = await store.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.Failed, state!.Status);
        Assert.Equal("Watch root is not available", state.LastError);
        Assert.True(state.IsUnresolved);
    }

    [Fact]
    public async Task ListUnresolvedExcludesCompletedWatches()
    {
        await MigrateAsync();
        SqliteWatchReconciliationStateStore store = new(_databasePath);
        WatchId pending = WatchId.New();
        WatchId completed = WatchId.New();

        await store.RequestAsync(pending, "lost", null, Now.AddSeconds(1), CancellationToken.None);
        await store.RequestAsync(completed, "lost", null, Now, CancellationToken.None);
        await store.BeginAsync(completed, Now.AddSeconds(2), CancellationToken.None);
        await store.CompleteAsync(completed, Now.AddSeconds(3), CancellationToken.None);

        IReadOnlyList<WatchReconciliationState> unresolved = await store.ListUnresolvedAsync(CancellationToken.None);

        WatchReconciliationState state = Assert.Single(unresolved);
        Assert.Equal(pending, state.WatchId);
    }

    private async Task MigrateAsync()
    {
        SqliteLocalDatabaseMigrator migrator = new(_databasePath);
        await migrator.MigrateAsync(CancellationToken.None);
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
}
