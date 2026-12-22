using Labrydor.Application.Events;
using Labrydor.Application.Tests.Events;
using Labrydor.Application.Tests.Reconciliation;
using Labrydor.Application.Watches.Filtering;
using Labrydor.Application.Workflows;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Tests.Workflows;

public sealed class WorkflowExecutionRunnerTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 29, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RunsActionsInOrderAndSucceeds()
    {
        Harness harness = new();
        List<WorkflowActionKind> order = new();

        harness.Configure(
            WorkflowTestConfiguration.Action(1, WorkflowActionKind.CopyFile),
            WorkflowTestConfiguration.Action(2, WorkflowActionKind.WriteStructuredLog));
        await harness.DispatchAsync();

        WorkflowExecutionRunner runner = harness.BuildRunner(
            Record(order, WorkflowActionKind.CopyFile),
            Record(order, WorkflowActionKind.WriteStructuredLog));

        WorkflowRunResult result = await runner.RunDueAsync(CancellationToken.None);

        Assert.Equal(1, result.Succeeded);
        Assert.Equal(new[] { WorkflowActionKind.CopyFile, WorkflowActionKind.WriteStructuredLog }, order);
        Assert.Equal(ExecutionStatus.Succeeded, harness.Execution().Status);
        Assert.All(harness.Executions.Actions.Values, action => Assert.Equal(ExecutionStatus.Succeeded, action.Status));
    }

    [Fact]
    public async Task PermanentFailureFailsWorkflowWithStructuredResult()
    {
        Harness harness = new();
        harness.Configure(WorkflowTestConfiguration.Action(1, WorkflowActionKind.CopyFile));
        await harness.DispatchAsync();

        WorkflowExecutionRunner runner = harness.BuildRunner(
            FakeWorkflowActionExecutor.Always(WorkflowActionKind.CopyFile,
                WorkflowActionResult.Permanent("SourceMissing", "source not found")));

        WorkflowRunResult result = await runner.RunDueAsync(CancellationToken.None);

        Assert.Equal(1, result.Failed);
        Assert.Equal(ExecutionStatus.Failed, harness.Execution().Status);
        ActionExecutionState action = Assert.Single(harness.Executions.Actions.Values);
        Assert.Equal(ExecutionStatus.Failed, action.Status);
        Assert.Equal("SourceMissing", action.ResultCode);
    }

    [Fact]
    public async Task RetryableFailureSchedulesRetryThenSucceeds()
    {
        Harness harness = new();
        harness.Configure(WorkflowTestConfiguration.Action(1, WorkflowActionKind.CopyFile));
        await harness.DispatchAsync();

        FakeWorkflowActionExecutor executor = new(WorkflowActionKind.CopyFile, (context, _) =>
            Task.FromResult(context.Attempt == 1
                ? WorkflowActionResult.Retryable("Locked", "file is locked")
                : WorkflowActionResult.Succeeded("Copied")));

        WorkflowExecutionRunner runner = harness.BuildRunner(executor);

        WorkflowRunResult first = await runner.RunDueAsync(CancellationToken.None);
        Assert.Equal(1, first.WaitingForRetry);
        Assert.Equal(ExecutionStatus.WaitingForRetry, harness.Execution().Status);
        Assert.NotNull(harness.Execution().NextRetryAtUtc);

        // Not yet due: nothing runs.
        Assert.Equal(0, (await runner.RunDueAsync(CancellationToken.None)).Advanced);

        harness.Clock.UtcNow = harness.Execution().NextRetryAtUtc!.Value;
        WorkflowRunResult second = await runner.RunDueAsync(CancellationToken.None);

        Assert.Equal(1, second.Succeeded);
        Assert.Equal(ExecutionStatus.Succeeded, harness.Execution().Status);
        Assert.Equal(new[] { 1, 2 }, executor.Attempts);
        Assert.Equal(2, executor.AttemptTokens.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task CrashAfterEffectReplaysWithSameTokenWithoutDuplicatingKeyedEffect()
    {
        Harness harness = new();
        harness.Configure(WorkflowTestConfiguration.Action(1, WorkflowActionKind.HttpRequest));
        await harness.DispatchAsync();

        HashSet<string> observedTokens = new(StringComparer.Ordinal);
        int externalEffects = 0;
        FakeWorkflowActionExecutor executor = new(WorkflowActionKind.HttpRequest, (context, _) =>
        {
            if (observedTokens.Add(context.AttemptToken))
            {
                externalEffects++;
            }

            return Task.FromResult(WorkflowActionResult.Succeeded("Accepted"));
        });
        WorkflowExecutionRunner runner = harness.BuildRunner(executor);
        harness.Executions.ThrowOnNextSucceededActionUpsert = true;

        await Assert.ThrowsAsync<InvalidOperationException>(() => runner.RunDueAsync(CancellationToken.None));
        ActionExecutionState orphaned = Assert.Single(harness.Executions.Actions.Values);
        Assert.Equal(ExecutionStatus.Running, orphaned.Status);
        Assert.False(string.IsNullOrWhiteSpace(orphaned.AttemptToken));

        WorkflowRunResult replay = await runner.RunDueAsync(CancellationToken.None);

        Assert.Equal(1, replay.Succeeded);
        Assert.Equal(1, externalEffects);
        Assert.Equal(2, executor.AttemptTokens.Count);
        Assert.Single(executor.AttemptTokens.Distinct(StringComparer.Ordinal));
        Assert.Equal(orphaned.AttemptToken, harness.Executions.Actions.Values.Single().AttemptToken);
    }

    [Fact]
    public async Task StartupRecoveryRequeuesWorkflowButSuppressesStartedProcessReplay()
    {
        Harness harness = new();
        harness.Configure(WorkflowTestConfiguration.Action(1, WorkflowActionKind.ExecuteProcess));
        await harness.DispatchAsync();

        WorkflowExecutionState workflow = harness.Execution();
        harness.Executions.Workflows[workflow.Id] = workflow with { Status = ExecutionStatus.Running };
        ActionExecutionState action = Assert.Single(harness.Executions.Actions.Values);
        harness.Executions.Actions[action.Id] = action with
        {
            Status = ExecutionStatus.Running,
            Attempt = 1,
            AttemptToken = "stable-token",
            EffectStartedAtUtc = Now
        };

        int recovered = await harness.Executions.RecoverOrphanedExecutionsAsync(Now.AddMinutes(1), CancellationToken.None);
        FakeWorkflowActionExecutor executor = FakeWorkflowActionExecutor.Always(
            WorkflowActionKind.ExecuteProcess,
            WorkflowActionResult.Succeeded("Ran"));

        WorkflowRunResult result = await harness.BuildRunner(executor).RunDueAsync(CancellationToken.None);

        Assert.Equal(1, recovered);
        Assert.Equal(1, result.Failed);
        Assert.Empty(executor.Attempts);
        ActionExecutionState suppressed = Assert.Single(harness.Executions.Actions.Values);
        Assert.Equal(ExecutionStatus.Failed, suppressed.Status);
        Assert.Equal("CrashReplaySuppressed", suppressed.ResultCode);
        Assert.Equal("stable-token", suppressed.AttemptToken);
    }

    [Fact]
    public async Task RestartResumesAtFirstUnfinishedActionWithoutRepeatingSucceeded()
    {
        Harness harness = new();
        harness.Configure(
            WorkflowTestConfiguration.Action(1, WorkflowActionKind.CopyFile),
            WorkflowTestConfiguration.Action(2, WorkflowActionKind.WriteStructuredLog));
        await harness.DispatchAsync();

        // Simulate a crash after the first action succeeded: mark it succeeded, leave the execution running.
        harness.MarkFirstActionSucceeded();

        List<WorkflowActionKind> order = new();
        WorkflowExecutionRunner runner = harness.BuildRunner(
            Record(order, WorkflowActionKind.CopyFile),
            Record(order, WorkflowActionKind.WriteStructuredLog));

        await runner.RunDueAsync(CancellationToken.None);

        Assert.Equal(new[] { WorkflowActionKind.WriteStructuredLog }, order);
        Assert.Equal(ExecutionStatus.Succeeded, harness.Execution().Status);
    }

    [Fact]
    public async Task MissingExecutorFailsWorkflow()
    {
        Harness harness = new();
        harness.Configure(WorkflowTestConfiguration.Action(1, WorkflowActionKind.SendEmail));
        await harness.DispatchAsync();

        WorkflowExecutionRunner runner = harness.BuildRunner(/* no executors */);

        WorkflowRunResult result = await runner.RunDueAsync(CancellationToken.None);

        Assert.Equal(1, result.Failed);
        ActionExecutionState action = Assert.Single(harness.Executions.Actions.Values);
        Assert.Equal("NoExecutor", action.ResultCode);
    }

    [Fact]
    public async Task ActionTimeoutIsRecordedAsRetryable()
    {
        Harness harness = new(new WorkflowSchedulerOptions { ActionTimeout = TimeSpan.FromMilliseconds(50) });
        harness.Configure(WorkflowTestConfiguration.Action(1, WorkflowActionKind.ExecuteProcess));
        await harness.DispatchAsync();

        FakeWorkflowActionExecutor executor = new(WorkflowActionKind.ExecuteProcess, async (_, token) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(30), token);
            return WorkflowActionResult.Succeeded("Ran");
        });

        WorkflowExecutionRunner runner = harness.BuildRunner(executor);

        WorkflowRunResult result = await runner.RunDueAsync(CancellationToken.None);

        Assert.Equal(1, result.WaitingForRetry);
        ActionExecutionState action = Assert.Single(harness.Executions.Actions.Values);
        Assert.Equal("TimedOut", action.ResultCode);
    }

    private static FakeWorkflowActionExecutor Record(List<WorkflowActionKind> order, WorkflowActionKind kind)
        => new(kind, (context, _) =>
        {
            order.Add(context.Action.Kind);
            return Task.FromResult(WorkflowActionResult.Succeeded("OK"));
        });

    [Fact]
    public async Task QueuedExecutionUsesDispatchTimeDefinitionSnapshotAfterConfigEdit()
    {
        Harness harness = new();
        Domain.Configuration.WorkflowActionDefinition originalAction = new(
            WorkflowActionId.New(),
            1,
            "Copy",
            WorkflowActionKind.CopyFile,
            new Dictionary<string, string> { ["tag"] = "v1" });
        harness.Configure(originalAction);
        await harness.DispatchAsync();

        harness.Configure(new Domain.Configuration.WorkflowActionDefinition(
            WorkflowActionId.New(),
            1,
            "Copy",
            WorkflowActionKind.CopyFile,
            new Dictionary<string, string> { ["tag"] = "v2" }));

        string? observedTag = null;
        WorkflowExecutionRunner runner = harness.BuildRunner(new FakeWorkflowActionExecutor(
            WorkflowActionKind.CopyFile,
            (context, _) =>
            {
                observedTag = context.Action.Parameters["tag"];
                return Task.FromResult(WorkflowActionResult.Succeeded("Copied", "ok"));
            }));

        WorkflowRunResult result = await runner.RunDueAsync(CancellationToken.None);

        Assert.Equal(1, result.Succeeded);
        Assert.Equal("v1", observedTag);
    }

    private sealed class Harness
    {
        private readonly WorkflowSchedulerOptions _options;
        private WatchId _watchId;
        private WorkflowId _workflowId;

        public Harness(WorkflowSchedulerOptions? options = null)
        {
            _options = options ?? new WorkflowSchedulerOptions();
        }

        public InMemoryLogicalFilesystemEventStore Logical { get; } = new();

        public InMemoryWorkflowExecutionStore Executions { get; } = new();

        public WorkflowTestConfiguration Config { get; } = new();

        public MutableClock Clock { get; } = new(Now);

        public void Configure(params Domain.Configuration.WorkflowActionDefinition[] actions)
        {
            _watchId = WatchId.New();
            _workflowId = WorkflowId.New();
            Config.Set(WorkflowTestConfiguration.Configuration(
                WorkflowTestConfiguration.Watch(_watchId, _workflowId),
                WorkflowTestConfiguration.Workflow(_workflowId, actions)));
        }

        public async Task DispatchAsync()
        {
            LogicalFilesystemEvent logicalEvent = new(
                LogicalFilesystemEventId.New(),
                RawEventId: null,
                _watchId,
                FilesystemEventKind.FileCreated,
                @"C:\Incoming\a.csv",
                PreviousPath: null,
                Now,
                Now,
                LogicalFilesystemEventStatus.Ready,
                CorrelationKey: "KEY");
            Logical.Events[logicalEvent.Id] = logicalEvent;

            WorkflowDispatcher dispatcher = new(
                Logical,
                Executions,
                Config,
                new WatchFilterEvaluator(new WatchFilterOptions()),
                Clock,
                _options);
            await dispatcher.DispatchDueAsync(CancellationToken.None);
        }

        public WorkflowExecutionRunner BuildRunner(params IWorkflowActionExecutor[] executors)
            => new(
                Executions,
                Logical,
                Config,
                new WorkflowActionExecutorRegistry(executors),
                new KeyedConcurrencyLimiter(),
                Clock,
                _options);

        public WorkflowExecutionState Execution() => Executions.Workflows.Values.Single();

        public void MarkFirstActionSucceeded()
        {
            Domain.Configuration.WorkflowDefinition workflow = Config.ReadAsync(CancellationToken.None).Result.Workflows.Single();
            WorkflowActionId firstActionId = workflow.Actions.OrderBy(action => action.Order).First().Id;

            ActionExecutionState first = Executions.Actions.Values.Single(action => action.ActionId == firstActionId);
            Executions.Actions[first.Id] = first with { Status = ExecutionStatus.Succeeded, Attempt = 1 };
        }
    }
}
