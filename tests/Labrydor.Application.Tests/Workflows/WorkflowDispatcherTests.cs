using Labrydor.Application.Configuration;
using Labrydor.Application.Events;
using Labrydor.Application.Tests.Events;
using Labrydor.Application.Tests.Reconciliation;
using Labrydor.Application.Watches.Filtering;
using Labrydor.Application.Workflows;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Watches.Filtering;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Tests.Workflows;

public sealed class WorkflowDispatcherTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task DispatchesEligibleEventIntoExecutionWithActions()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        WorkflowId workflowId = WorkflowId.New();

        harness.Configure(
            WorkflowTestConfiguration.Watch(watchId, workflowId),
            WorkflowTestConfiguration.Workflow(
                workflowId,
                WorkflowTestConfiguration.Action(1, WorkflowActionKind.CopyFile),
                WorkflowTestConfiguration.Action(2, WorkflowActionKind.WriteStructuredLog)));

        LogicalFilesystemEvent ready = harness.AddReady(watchId, @"C:\Incoming\a.csv");

        WorkflowDispatchResult result = await harness.Dispatcher.DispatchDueAsync(CancellationToken.None);

        Assert.Equal(1, result.Dispatched);
        WorkflowExecutionState execution = Assert.Single(harness.Executions.Workflows.Values);
        Assert.Equal(workflowId, execution.WorkflowId);
        Assert.Equal(ExecutionStatus.Pending, execution.Status);
        Assert.Equal(2, harness.Executions.Actions.Count);
        Assert.Equal(LogicalFilesystemEventStatus.Dispatched, harness.Logical.Events[ready.Id].Status);
    }

    [Fact]
    public async Task ExcludedEventIsMarkedFilteredAndNotDispatched()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        WorkflowId workflowId = WorkflowId.New();

        harness.Configure(
            WorkflowTestConfiguration.Watch(watchId, workflowId, filters: new[]
            {
                WatchFilter.Extension(WatchFilterEffect.Exclude, "tmp")
            }),
            WorkflowTestConfiguration.Workflow(workflowId, WorkflowTestConfiguration.Action(1, WorkflowActionKind.CopyFile)));

        LogicalFilesystemEvent ready = harness.AddReady(watchId, @"C:\Incoming\scratch.tmp");

        WorkflowDispatchResult result = await harness.Dispatcher.DispatchDueAsync(CancellationToken.None);

        Assert.Equal(1, result.Filtered);
        Assert.Empty(harness.Executions.Workflows);
        Assert.Equal(LogicalFilesystemEventStatus.Filtered, harness.Logical.Events[ready.Id].Status);
    }

    [Fact]
    public async Task EventKindNotSelectedByWatchIsFilteredNotDispatched()
    {
        // Rescans (reconciliation, polling) report every kind of change; the watch's selection must still hold.
        Harness harness = new();
        WatchId watchId = WatchId.New();
        WorkflowId workflowId = WorkflowId.New();

        harness.Configure(
            WorkflowTestConfiguration.Watch(watchId, workflowId),
            WorkflowTestConfiguration.Workflow(workflowId, WorkflowTestConfiguration.Action(1, WorkflowActionKind.MoveFile)));

        LogicalFilesystemEvent deleted = harness.AddReady(watchId, @"C:\Incoming\a.csv", FilesystemEventKind.FileDeleted);

        WorkflowDispatchResult result = await harness.Dispatcher.DispatchDueAsync(CancellationToken.None);

        Assert.Equal(0, result.Dispatched);
        Assert.Equal(1, result.Filtered);
        Assert.Empty(harness.Executions.Workflows);
        Assert.Equal(LogicalFilesystemEventStatus.Filtered, harness.Logical.Events[deleted.Id].Status);
    }

    [Fact]
    public async Task FileDoneDispatchesCreatedAndRenamedAndFiltersStandaloneModified()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        WorkflowId workflowId = WorkflowId.New();

        harness.Configure(
            new Domain.Configuration.WatchDefinition(
                watchId,
                "Incoming",
                @"C:\Incoming",
                WatchMonitoringMode.Automatic,
                new[] { FilesystemEventKind.FileDone },
                workflowId,
                Domain.Configuration.ConfigurationObjectOwnership.LocalOwned),
            WorkflowTestConfiguration.Workflow(workflowId, WorkflowTestConfiguration.Action(1, WorkflowActionKind.CopyFile)));

        LogicalFilesystemEvent created = harness.AddReady(watchId, @"C:\Incoming\run1.tdms", FilesystemEventKind.FileCreated);
        LogicalFilesystemEvent renamed = harness.AddReady(watchId, @"C:\Incoming\run2.tdms", FilesystemEventKind.FileRenamed);
        LogicalFilesystemEvent modified = harness.AddReady(watchId, @"C:\Incoming\existing.tdms", FilesystemEventKind.FileModified);

        WorkflowDispatchResult result = await harness.Dispatcher.DispatchDueAsync(CancellationToken.None);

        Assert.Equal(2, result.Dispatched);
        Assert.Equal(1, result.Filtered);
        Assert.Equal(LogicalFilesystemEventStatus.Dispatched, harness.Logical.Events[created.Id].Status);
        Assert.Equal(LogicalFilesystemEventStatus.Dispatched, harness.Logical.Events[renamed.Id].Status);
        Assert.Equal(LogicalFilesystemEventStatus.Filtered, harness.Logical.Events[modified.Id].Status);
    }

    [Fact]
    public async Task FilterEvaluationErrorFailsEventVisiblyWithoutDropping()
    {
        Harness harness = new(new WatchFilterOptions { RegexMatchTimeout = TimeSpan.FromMilliseconds(50) });
        WatchId watchId = WatchId.New();
        WorkflowId workflowId = WorkflowId.New();

        harness.Configure(
            WorkflowTestConfiguration.Watch(watchId, workflowId, filters: new[]
            {
                WatchFilter.Regex(WatchFilterEffect.Include, "^(a+)+$")
            }),
            WorkflowTestConfiguration.Workflow(workflowId, WorkflowTestConfiguration.Action(1, WorkflowActionKind.CopyFile)));

        LogicalFilesystemEvent ready = harness.AddReady(watchId, new string('a', 40) + "!");

        WorkflowDispatchResult result = await harness.Dispatcher.DispatchDueAsync(CancellationToken.None);

        Assert.Equal(1, result.Failed);
        Assert.Empty(harness.Executions.Workflows);
        Assert.Equal(LogicalFilesystemEventStatus.Failed, harness.Logical.Events[ready.Id].Status);
    }

    [Fact]
    public async Task EventForUnknownWatchIsFiltered()
    {
        Harness harness = new();
        LogicalFilesystemEvent ready = harness.AddReady(WatchId.New(), @"C:\Incoming\a.csv");

        WorkflowDispatchResult result = await harness.Dispatcher.DispatchDueAsync(CancellationToken.None);

        Assert.Equal(1, result.Filtered);
        Assert.Equal(LogicalFilesystemEventStatus.Filtered, harness.Logical.Events[ready.Id].Status);
    }

    [Fact]
    public async Task DispatchIsIdempotentForAnAlreadyDispatchedEvent()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        WorkflowId workflowId = WorkflowId.New();

        harness.Configure(
            WorkflowTestConfiguration.Watch(watchId, workflowId),
            WorkflowTestConfiguration.Workflow(workflowId, WorkflowTestConfiguration.Action(1, WorkflowActionKind.CopyFile)));

        LogicalFilesystemEvent ready = harness.AddReady(watchId, @"C:\Incoming\a.csv");

        await harness.Dispatcher.DispatchDueAsync(CancellationToken.None);

        // Re-mark ready (as if a crash left it ready after the execution was created) and dispatch again.
        harness.Logical.Events[ready.Id] = harness.Logical.Events[ready.Id] with { Status = LogicalFilesystemEventStatus.Ready };
        WorkflowDispatchResult second = await harness.Dispatcher.DispatchDueAsync(CancellationToken.None);

        Assert.Equal(1, second.Skipped);
        Assert.Single(harness.Executions.Workflows);
    }

    private sealed class Harness
    {
        public InMemoryLogicalFilesystemEventStore Logical { get; } = new();

        public InMemoryWorkflowExecutionStore Executions { get; } = new();

        public WorkflowTestConfiguration Config { get; } = new();

        public WorkflowDispatcher Dispatcher { get; }

        public Harness(WatchFilterOptions? filterOptions = null)
        {
            WatchFilterEvaluator evaluator = new(filterOptions ?? new WatchFilterOptions());
            Dispatcher = new WorkflowDispatcher(
                Logical,
                Executions,
                Config,
                evaluator,
                new MutableClock(Now),
                new WorkflowSchedulerOptions());
        }

        public void Configure(Domain.Configuration.WatchDefinition watch, Domain.Configuration.WorkflowDefinition workflow)
            => Config.Set(WorkflowTestConfiguration.Configuration(watch, workflow));

        public LogicalFilesystemEvent AddReady(
            WatchId watchId,
            string path,
            FilesystemEventKind kind = FilesystemEventKind.FileCreated)
        {
            LogicalFilesystemEvent logicalEvent = new(
                LogicalFilesystemEventId.New(),
                RawEventId: null,
                watchId,
                kind,
                path,
                PreviousPath: null,
                Now,
                Now,
                LogicalFilesystemEventStatus.Ready,
                CorrelationKey: path.ToUpperInvariant());
            Logical.Events[logicalEvent.Id] = logicalEvent;
            return logicalEvent;
        }
    }
}
