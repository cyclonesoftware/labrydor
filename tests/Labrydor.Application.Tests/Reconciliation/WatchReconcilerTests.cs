using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Reconciliation;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Reconciliation;

public sealed class WatchReconcilerTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task FirstReconciliationEstablishesBaselineWithoutRecoveredEvents()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        await harness.RequestReconciliation(watchId);

        harness.Scanner = new FakeDirectoryInventoryScanner(
            FakeDirectoryInventoryScanner.Tree(File(@"C:\w\a.txt", 10)));

        ReconciliationOutcome outcome = await harness.Reconcile(watchId);

        Assert.Equal(ReconciliationResult.Completed, outcome.Result);
        Assert.True(outcome.BaselineEstablished);
        Assert.Equal(0, outcome.RecoveredEventCount);
        Assert.Empty(harness.Sink.Enqueued);
        Assert.Equal(1, harness.Inventory.SaveCount);

        WatchReconciliationState? state = await harness.States.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.Completed, state!.Status);
    }

    [Fact]
    public async Task ReconciliationEnqueuesRecoveredEventsFromBaselineComparison()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();

        // Seed a baseline: a.txt (10 bytes) and gone.txt exist.
        await harness.Inventory.SaveAsync(
            DirectorySnapshot.Create(watchId, Now, new[]
            {
                File(@"C:\w\a.txt", 10),
                File(@"C:\w\gone.txt", 5)
            }),
            CancellationToken.None);
        await harness.RequestReconciliation(watchId);

        // Current tree: a.txt grew, gone.txt removed, new.txt added.
        harness.Scanner = new FakeDirectoryInventoryScanner(
            FakeDirectoryInventoryScanner.Tree(
                File(@"C:\w\a.txt", 20),
                File(@"C:\w\new.txt", 3)));

        ReconciliationOutcome outcome = await harness.Reconcile(watchId);

        Assert.Equal(ReconciliationResult.Completed, outcome.Result);
        Assert.False(outcome.BaselineEstablished);
        Assert.Equal(3, outcome.RecoveredEventCount);

        Assert.Contains(harness.Sink.Enqueued, c => c.Kind == FilesystemEventKind.FileCreated && c.Path == @"C:\w\new.txt");
        Assert.Contains(harness.Sink.Enqueued, c => c.Kind == FilesystemEventKind.FileModified && c.Path == @"C:\w\a.txt");
        Assert.Contains(harness.Sink.Enqueued, c => c.Kind == FilesystemEventKind.FileDeleted && c.Path == @"C:\w\gone.txt");
    }

    [Fact]
    public async Task MissingDirectoryFailsReconciliationWithoutMarkingHealthy()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        await harness.RequestReconciliation(watchId);

        harness.Scanner = new FakeDirectoryInventoryScanner(FakeDirectoryInventoryScanner.MissingRoot());

        ReconciliationOutcome outcome = await harness.Reconcile(watchId);

        Assert.Equal(ReconciliationResult.Failed, outcome.Result);
        Assert.Empty(harness.Sink.Enqueued);
        Assert.Equal(0, harness.Inventory.SaveCount);

        WatchReconciliationState? state = await harness.States.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.Failed, state!.Status);
        Assert.Contains("not currently available", state.LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task BoundedScanFailsReconciliation()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        await harness.RequestReconciliation(watchId);

        harness.Scanner = new FakeDirectoryInventoryScanner(
            FakeDirectoryInventoryScanner.Bounded(File(@"C:\w\a.txt", 1)));

        ReconciliationOutcome outcome = await harness.Reconcile(watchId);

        Assert.Equal(ReconciliationResult.Failed, outcome.Result);
        WatchReconciliationState? state = await harness.States.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.Failed, state!.Status);
        Assert.Contains("exceeded", state.LastError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task IncompatibleBaselineRebuildsWithoutRecoveredEvents()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        harness.Inventory.Incompatible.Add(watchId);
        await harness.RequestReconciliation(watchId);

        harness.Scanner = new FakeDirectoryInventoryScanner(
            FakeDirectoryInventoryScanner.Tree(File(@"C:\w\a.txt", 10)));

        ReconciliationOutcome outcome = await harness.Reconcile(watchId);

        Assert.Equal(ReconciliationResult.Completed, outcome.Result);
        Assert.True(outcome.BaselineEstablished);
        Assert.Empty(harness.Sink.Enqueued);
        Assert.Equal(1, harness.Inventory.SaveCount);
    }

    [Fact]
    public async Task CancellationMidScanLeavesReconciliationInProgress()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        await harness.RequestReconciliation(watchId);

        harness.Scanner = new FakeDirectoryInventoryScanner(ct =>
        {
            ct.ThrowIfCancellationRequested();
            return FakeDirectoryInventoryScanner.Tree();
        });

        using CancellationTokenSource cts = new();
        cts.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => harness.Reconcile(watchId, cts.Token));

        // The state must remain in progress so a restart re-runs it rather than silently resuming.
        WatchReconciliationState? state = await harness.States.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.InProgress, state!.Status);
        Assert.Equal(0, harness.Inventory.SaveCount);
    }

    private static DirectorySnapshotEntry File(string path, long length)
        => new(path, IsDirectory: false, length, Now);

    private sealed class Harness
    {
        public InMemoryWatchReconciliationStateStore States { get; } = new();

        public InMemoryReconciliationInventoryStore Inventory { get; } = new();

        public RecordingRawFilesystemEventSink Sink { get; } = new();

        public MutableClock Clock { get; } = new(Now);

        public FakeDirectoryInventoryScanner Scanner { get; set; }
            = new(FakeDirectoryInventoryScanner.Tree());

        public Task RequestReconciliation(WatchId watchId)
            => States.RequestAsync(watchId, "continuity lost", provider: null, Now.AddSeconds(-1), CancellationToken.None);

        public Task<ReconciliationOutcome> Reconcile(WatchId watchId, CancellationToken cancellationToken = default)
        {
            WatchReconciler reconciler = new(States, Inventory, Scanner, Sink, Clock);
            return reconciler.ReconcileAsync(
                new ReconciliationRequest(watchId, @"C:\w", Recursive: true, MaxEntries: 1000, "continuity lost"),
                cancellationToken);
        }
    }
}
