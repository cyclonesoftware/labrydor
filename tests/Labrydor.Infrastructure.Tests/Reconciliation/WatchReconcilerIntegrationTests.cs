using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Reconciliation;
using Labrydor.Domain.Watches;
using Labrydor.Infrastructure.Persistence;
using Labrydor.Infrastructure.Reconciliation;
using Labrydor.Infrastructure.Tests.Monitoring;
using Microsoft.Data.Sqlite;

namespace Labrydor.Infrastructure.Tests.Reconciliation;

/// <summary>
/// End-to-end reconciliation over a real filesystem, SQLite persistence, and the shared directory
/// scanner. Exercises the acceptance criteria: recovered events from an actual expected-vs-actual
/// comparison, durable completion that survives a restart, and re-running a reconciliation that a
/// restart left in progress.
/// </summary>
public sealed class WatchReconcilerIntegrationTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);

    private readonly string _workingRoot;
    private readonly string _databasePath;

    public WatchReconcilerIntegrationTests()
    {
        string directory = Path.Combine(Path.GetTempPath(), "LabrydorTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        _workingRoot = Path.Combine(directory, "watch");
        Directory.CreateDirectory(_workingRoot);
        _databasePath = Path.Combine(directory, "agent.db");
    }

    [Fact]
    public async Task ReconciliationRecoversChangesMissedWhileMonitoringWasBlind()
    {
        await MigrateAsync();
        WatchId watchId = WatchId.New();

        SqliteWatchReconciliationStateStore states = new(_databasePath);
        SqliteReconciliationInventoryStore inventory = new(_databasePath);
        RecordingRawFilesystemEventSink sink = new();
        MutableTestClock clock = new(Start);
        WatchReconciler reconciler = new(states, inventory, new FilesystemDirectoryInventoryScanner(), sink, clock);

        // First pass: establish a baseline with one file present.
        await File.WriteAllTextAsync(Path.Combine(_workingRoot, "keep.txt"), "one");
        await states.RequestAsync(watchId, "initial", null, clock.UtcNow, CancellationToken.None);
        ReconciliationOutcome first = await reconciler.ReconcileAsync(Request(watchId), CancellationToken.None);

        Assert.Equal(ReconciliationResult.Completed, first.Result);
        Assert.True(first.BaselineEstablished);
        Assert.Empty(sink.Changes);

        // While "blind": add a file and remove the baseline file.
        await File.WriteAllTextAsync(Path.Combine(_workingRoot, "added.txt"), "two");
        File.Delete(Path.Combine(_workingRoot, "keep.txt"));

        clock.Advance(TimeSpan.FromMinutes(1));
        await states.RequestAsync(watchId, "USN journal wrapped", null, clock.UtcNow, CancellationToken.None);
        ReconciliationOutcome second = await reconciler.ReconcileAsync(Request(watchId), CancellationToken.None);

        Assert.Equal(ReconciliationResult.Completed, second.Result);
        Assert.False(second.BaselineEstablished);
        Assert.Contains(sink.Changes, c => c.Kind == FilesystemEventKind.FileCreated && c.Path.EndsWith("added.txt", StringComparison.Ordinal));
        Assert.Contains(sink.Changes, c => c.Kind == FilesystemEventKind.FileDeleted && c.Path.EndsWith("keep.txt", StringComparison.Ordinal));

        // Completion is durable across a restart (fresh store instance).
        WatchReconciliationState? persisted = await new SqliteWatchReconciliationStateStore(_databasePath)
            .GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.Completed, persisted!.Status);
    }

    [Fact]
    public async Task ReconciliationLeftInProgressByARestartRunsToCompletion()
    {
        await MigrateAsync();
        WatchId watchId = WatchId.New();

        SqliteWatchReconciliationStateStore states = new(_databasePath);
        SqliteReconciliationInventoryStore inventory = new(_databasePath);
        MutableTestClock clock = new(Start);

        // Simulate a crash mid-reconciliation: requested then begun, never completed.
        await states.RequestAsync(watchId, "lost", null, clock.UtcNow, CancellationToken.None);
        await states.BeginAsync(watchId, clock.UtcNow, CancellationToken.None);

        WatchReconciliationState? crashed = await states.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.InProgress, crashed!.Status);

        // Restart: the coordinator re-runs the outstanding reconciliation.
        RecordingRawFilesystemEventSink sink = new();
        WatchReconciler reconciler = new(states, inventory, new FilesystemDirectoryInventoryScanner(), sink, clock);
        WatchReconciliationCoordinator coordinator = new(states, reconciler, new SingleTargetResolver(watchId, _workingRoot));

        IReadOnlyList<ReconciliationOutcome> outcomes = await coordinator.RunOutstandingAsync(CancellationToken.None);

        Assert.Single(outcomes);
        WatchReconciliationState? resolved = await states.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.Completed, resolved!.Status);
        Assert.Equal(2, resolved.Attempts);
    }

    private ReconciliationRequest Request(WatchId watchId)
        => new(watchId, _workingRoot, Recursive: true, MaxEntries: 10_000, "reconcile");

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

    private sealed class SingleTargetResolver : IReconciliationTargetResolver
    {
        private readonly WatchId _watchId;
        private readonly string _rootPath;

        public SingleTargetResolver(WatchId watchId, string rootPath)
        {
            _watchId = watchId;
            _rootPath = rootPath;
        }

        public Task<ReconciliationTarget?> ResolveAsync(WatchId watchId, CancellationToken cancellationToken)
            => Task.FromResult(watchId == _watchId
                ? new ReconciliationTarget(_watchId, _rootPath, Recursive: true, MaxEntries: 10_000)
                : null);
    }
}
