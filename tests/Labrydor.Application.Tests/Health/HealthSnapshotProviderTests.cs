using Labrydor.Application.Events;
using Labrydor.Application.Health;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Reconciliation;
using Labrydor.Application.Runtime;
using Labrydor.Application.Tests.Events;
using Labrydor.Application.Tests.LocalControl;
using Labrydor.Application.Tests.Reconciliation;
using Labrydor.Application.Tests.Workflows;
using Labrydor.Application.Workflows;
using Labrydor.Domain.Events;
using Labrydor.Domain.Nodes;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Tests.Health;

public sealed class HealthSnapshotProviderTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 30, 18, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task EmptySystemIsHealthyWithNoQueuePressure()
    {
        Harness harness = new();

        HealthSnapshot snapshot = await harness.Provider.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(OperationalStatus.Healthy, snapshot.Status);
        Assert.Equal(QueuePressureLevel.None, snapshot.QueuePressure);
        Assert.All(snapshot.Components, component => Assert.Equal(OperationalStatus.Healthy, component.Status));
    }

    [Fact]
    public async Task PendingQueueAtWarningThresholdProducesWarningPressure()
    {
        Harness harness = new(new HealthOptions { QueueWarningPendingCount = 3, QueueCriticalPendingCount = 10 });
        harness.Events.Seed(Raw(DurableFilesystemEventStatus.Pending), Raw(DurableFilesystemEventStatus.Pending), Raw(DurableFilesystemEventStatus.Pending));

        HealthSnapshot snapshot = await harness.Provider.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(OperationalStatus.Warning, snapshot.Status);
        Assert.Equal(QueuePressureLevel.Warning, snapshot.QueuePressure);
        Assert.Contains(snapshot.Components.SelectMany(c => c.Findings), f => f.Code == HealthFindingCodes.QueuePressureWarning);
    }

    [Fact]
    public async Task PendingQueueAtCriticalThresholdProducesDegradedPressure()
    {
        Harness harness = new(new HealthOptions { QueueWarningPendingCount = 1, QueueCriticalPendingCount = 2 });
        harness.Events.Seed(Raw(DurableFilesystemEventStatus.Pending), Raw(DurableFilesystemEventStatus.Pending));

        HealthSnapshot snapshot = await harness.Provider.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(OperationalStatus.Degraded, snapshot.Status);
        Assert.Equal(QueuePressureLevel.Critical, snapshot.QueuePressure);
        Assert.Contains(snapshot.Components.SelectMany(c => c.Findings), f => f.Code == HealthFindingCodes.QueuePressureCritical);
    }

    [Fact]
    public async Task FailedEventsAreAWarningEvenWithoutQueueDepth()
    {
        Harness harness = new();
        harness.Events.Seed(Raw(DurableFilesystemEventStatus.Failed));

        HealthSnapshot snapshot = await harness.Provider.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(OperationalStatus.Warning, snapshot.Status);
        Assert.Equal(QueuePressureLevel.None, snapshot.QueuePressure);
        Assert.Contains(snapshot.Components.SelectMany(c => c.Findings), f => f.Code == HealthFindingCodes.FailedEvents);
    }

    [Fact]
    public async Task StuckProcessingClaimsAreAWarning()
    {
        Harness harness = new(new HealthOptions { QueueWarningProcessingCount = 1 });
        harness.Events.Seed(Raw(DurableFilesystemEventStatus.Processing));

        HealthSnapshot snapshot = await harness.Provider.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(OperationalStatus.Warning, snapshot.Status);
        Assert.Contains(snapshot.Components.SelectMany(c => c.Findings), f => f.Code == HealthFindingCodes.QueueProcessingBacklog);
    }

    [Fact]
    public async Task FailedReconciliationMakesTheNodeFailedAndNamesTheWatch()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        harness.Reconciliation.Seed(new WatchReconciliationState(
            watchId,
            ReconciliationStatus.Failed,
            "root missing",
            "polling",
            Now,
            Now,
            Now,
            1,
            "Watch root is not available."));

        HealthSnapshot snapshot = await harness.Provider.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(OperationalStatus.Failed, snapshot.Status);
        HealthFinding finding = Assert.Single(snapshot.Components.SelectMany(c => c.Findings), f => f.Code == HealthFindingCodes.ReconciliationFailed);
        Assert.Equal(watchId.ToString(), finding.Target);
    }

    [Fact]
    public async Task PendingReconciliationIsReconcilingNotHealthy()
    {
        Harness harness = new();
        harness.Reconciliation.Seed(new WatchReconciliationState(
            WatchId.New(),
            ReconciliationStatus.Pending,
            "journal wrap",
            "usn",
            Now,
            null,
            null,
            0,
            null));

        HealthSnapshot snapshot = await harness.Provider.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(OperationalStatus.Reconciling, snapshot.Status);
    }

    [Fact]
    public async Task AllWatchesPausedIsPaused()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        WorkflowId workflowId = WorkflowId.New();
        harness.Config.Set(WorkflowTestConfiguration.Configuration(
            WorkflowTestConfiguration.Watch(watchId, workflowId),
            WorkflowTestConfiguration.Workflow(workflowId, WorkflowTestConfiguration.Action(1, WorkflowActionKind.WriteStructuredLog))));
        await harness.WatchControl.SetPausedAsync(watchId, true, Now, CancellationToken.None);

        HealthSnapshot snapshot = await harness.Provider.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(OperationalStatus.Paused, snapshot.Status);
        Assert.Contains(snapshot.Components.SelectMany(c => c.Findings), f => f.Code == HealthFindingCodes.AllWatchesPaused);
    }

    [Fact]
    public async Task FailedWorkflowsAreAWarningNotNodeFailure()
    {
        Harness harness = new();
        harness.Workflows.Workflows[WorkflowExecutionId.New()] = new WorkflowExecutionState(
            WorkflowExecutionId.New(),
            WorkflowId.New(),
            WatchId.New(),
            LogicalFilesystemEventId.New(),
            ExecutionStatus.Failed,
            Now,
            Now,
            Now,
            Now,
            1,
            null,
            "Action failed");

        HealthSnapshot snapshot = await harness.Provider.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(OperationalStatus.Warning, snapshot.Status);
        Assert.Contains(snapshot.Components.SelectMany(c => c.Findings), f => f.Code == HealthFindingCodes.FailedWorkflows);
    }

    [Fact]
    public async Task WorstContributorWinsOverAHealthyQueue()
    {
        Harness harness = new();
        harness.Reconciliation.Seed(new WatchReconciliationState(
            WatchId.New(),
            ReconciliationStatus.Failed,
            "failed",
            "polling",
            Now,
            Now,
            Now,
            1,
            "failed"));
        harness.Events.Seed(Raw(DurableFilesystemEventStatus.Pending));

        HealthSnapshot snapshot = await harness.Provider.GetSnapshotAsync(CancellationToken.None);

        Assert.Equal(OperationalStatus.Failed, snapshot.Status);
        Assert.Equal(QueuePressureLevel.None, snapshot.QueuePressure);
    }

    private static DurableFilesystemEvent Raw(DurableFilesystemEventStatus status, long sequence = 1)
    {
        return new DurableFilesystemEvent(
            sequence,
            FilesystemEventId.New(),
            WatchId.New(),
            FilesystemEventKind.FileCreated,
            @"C:\Incoming\a.csv",
            null,
            Now,
            Now,
            status,
            0,
            status == DurableFilesystemEventStatus.Failed ? "boom" : null);
    }

    private sealed class Harness
    {
        public InMemoryFilesystemEventStore Events { get; } = new();

        public InMemoryWatchReconciliationStateStore Reconciliation { get; } = new();

        public InMemoryWatchControlStore WatchControl { get; } = new();

        public InMemoryWorkflowExecutionStore Workflows { get; } = new();

        public WorkflowTestConfiguration Config { get; } = new();

        public HealthSnapshotProvider Provider { get; }

        public Harness(HealthOptions? options = null)
        {
            MutableClock clock = new(Now);
            LabrydorRuntimeInfo runtime = new(clock);
            HealthOptions healthOptions = options ?? new HealthOptions();
            Provider = new HealthSnapshotProvider(
                new IHealthContributor[]
                {
                    new RuntimeHealthContributor(runtime),
                    new QueueHealthContributor(Events, healthOptions),
                    new ReconciliationHealthContributor(Reconciliation),
                    new WatchControlHealthContributor(Config, WatchControl),
                    new WorkflowHealthContributor(Workflows)
                },
                runtime,
                clock);
        }
    }
}
