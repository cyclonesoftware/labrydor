using Labrydor.Application.Reconciliation;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Tests.Reconciliation;

public sealed class WatchReconciliationCoordinatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RunsPendingWatchesWhoseTargetResolves()
    {
        InMemoryWatchReconciliationStateStore store = new();
        WatchId watchId = WatchId.New();
        await store.RequestAsync(watchId, "lost", provider: null, Now, CancellationToken.None);

        RecordingReconciler reconciler = new();
        FakeReconciliationTargetResolver resolver = new();
        resolver.Add(watchId, @"C:\w");

        WatchReconciliationCoordinator coordinator = new(store, reconciler, resolver);

        IReadOnlyList<ReconciliationOutcome> outcomes = await coordinator.RunOutstandingAsync(CancellationToken.None);

        ReconciliationRequest request = Assert.Single(reconciler.Requests);
        Assert.Equal(watchId, request.WatchId);
        Assert.Equal(@"C:\w", request.RootPath);
        Assert.Single(outcomes);
    }

    [Fact]
    public async Task LeavesWatchPendingWhenTargetCannotBeResolved()
    {
        InMemoryWatchReconciliationStateStore store = new();
        WatchId watchId = WatchId.New();
        await store.RequestAsync(watchId, "lost", provider: null, Now, CancellationToken.None);

        RecordingReconciler reconciler = new();
        WatchReconciliationCoordinator coordinator = new(store, reconciler, new FakeReconciliationTargetResolver());

        await coordinator.RunOutstandingAsync(CancellationToken.None);

        Assert.Empty(reconciler.Requests);
        WatchReconciliationState? state = await store.GetAsync(watchId, CancellationToken.None);
        Assert.Equal(ReconciliationStatus.Pending, state!.Status);
    }

    [Fact]
    public async Task ReRunsAReconciliationLeftInProgressByARestart()
    {
        InMemoryWatchReconciliationStateStore store = new();
        WatchId watchId = WatchId.New();

        // Simulate a crash mid-reconciliation: a durable state left in progress.
        store.Seed(new WatchReconciliationState(
            watchId,
            ReconciliationStatus.InProgress,
            "lost",
            Provider: null,
            RequestedAtUtc: Now,
            StartedAtUtc: Now,
            CompletedAtUtc: null,
            Attempts: 1,
            LastError: null));

        RecordingReconciler reconciler = new();
        FakeReconciliationTargetResolver resolver = new();
        resolver.Add(watchId, @"C:\w");

        WatchReconciliationCoordinator coordinator = new(store, reconciler, resolver);

        await coordinator.RunOutstandingAsync(CancellationToken.None);

        Assert.Contains(reconciler.Requests, r => r.WatchId == watchId);
    }

    [Fact]
    public async Task GetUnresolvedSurfacesAffectedWatchesAndReasons()
    {
        InMemoryWatchReconciliationStateStore store = new();
        WatchId watchId = WatchId.New();
        await store.RequestAsync(watchId, "USN journal wrapped", provider: null, Now, CancellationToken.None);

        WatchReconciliationCoordinator coordinator = new(
            store,
            new RecordingReconciler(),
            new FakeReconciliationTargetResolver());

        IReadOnlyList<WatchReconciliationState> unresolved = await coordinator.GetUnresolvedAsync(CancellationToken.None);

        WatchReconciliationState state = Assert.Single(unresolved);
        Assert.Equal(watchId, state.WatchId);
        Assert.Equal("USN journal wrapped", state.Reason);
    }

    private sealed class RecordingReconciler : IWatchReconciler
    {
        public List<ReconciliationRequest> Requests { get; } = new();

        public Task<ReconciliationOutcome> ReconcileAsync(ReconciliationRequest request, CancellationToken cancellationToken)
        {
            Requests.Add(request);
            return Task.FromResult(new ReconciliationOutcome(
                request.WatchId,
                ReconciliationResult.Completed,
                RecoveredEventCount: 0,
                BaselineEstablished: true,
                request.Reason));
        }
    }

    private sealed class FakeReconciliationTargetResolver : IReconciliationTargetResolver
    {
        private readonly Dictionary<WatchId, ReconciliationTarget> _targets = new();

        public void Add(WatchId watchId, string rootPath)
            => _targets[watchId] = new ReconciliationTarget(watchId, rootPath, Recursive: true, MaxEntries: 1000);

        public Task<ReconciliationTarget?> ResolveAsync(WatchId watchId, CancellationToken cancellationToken)
            => Task.FromResult(_targets.TryGetValue(watchId, out ReconciliationTarget? target) ? target : null);
    }
}
