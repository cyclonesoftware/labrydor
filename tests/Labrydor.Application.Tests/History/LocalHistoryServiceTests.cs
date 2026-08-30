using Labrydor.Application.Events;
using Labrydor.Application.History;
using Labrydor.Application.LocalControl;
using Labrydor.Application.Persistence;
using Labrydor.Application.Tests.Events;
using Labrydor.Application.Tests.Workflows;
using Labrydor.Application.Workflows;
using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Tests.History;

public sealed class LocalHistoryServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 8, 30, 18, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task TraceWalksRawEventToLogicalEventToWorkflowToAction()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        DurableFilesystemEvent raw = Raw(watchId, sequence: 1);
        LogicalFilesystemEvent logical = Logical(watchId, raw.Id);
        WorkflowExecutionState execution = Execution(watchId, logical.Id);
        ActionExecutionState action = Action(execution.Id);

        harness.Raw.Seed(raw);
        harness.Logical.Events[logical.Id] = logical;
        harness.Logical.SourceRawEventIds[logical.Id] = new List<FilesystemEventId> { raw.Id };
        harness.Workflows.Workflows[execution.Id] = execution;
        harness.Workflows.Actions[action.Id] = action;

        EventTrace? fromRaw = await harness.History.TraceRawEventAsync(raw.Id, CancellationToken.None);
        EventTrace? fromLogical = await harness.History.TraceLogicalEventAsync(logical.Id, CancellationToken.None);
        EventTrace? fromWorkflow = await harness.History.TraceWorkflowExecutionAsync(execution.Id, CancellationToken.None);

        Assert.NotNull(fromRaw);
        Assert.Equal(raw.Id, Assert.Single(fromRaw.RawEvents).Id);
        Assert.Equal(logical.Id, fromRaw.LogicalEvent!.Id);
        Assert.Equal(execution.Id, fromRaw.WorkflowExecution!.Id);
        Assert.Equal(action.Id, Assert.Single(fromRaw.Actions).Id);

        Assert.Equal(fromRaw.LogicalEvent.Id, fromLogical!.LogicalEvent!.Id);
        Assert.Equal(fromRaw.WorkflowExecution.Id, fromWorkflow!.WorkflowExecution!.Id);
        Assert.Equal(raw.Path, fromRaw.LogicalEvent.Path);
        Assert.Equal(raw.Path, fromRaw.WorkflowExecution is null ? null : fromRaw.LogicalEvent.Path);
    }

    [Fact]
    public async Task TraceOfUnknownRawEventIsNull()
    {
        Harness harness = new();
        EventTrace? trace = await harness.History.TraceRawEventAsync(FilesystemEventId.New(), CancellationToken.None);
        Assert.Null(trace);
    }

    [Fact]
    public async Task RawEventWithoutLogicalEventStillReturnsTheRawRow()
    {
        Harness harness = new();
        DurableFilesystemEvent raw = Raw(WatchId.New(), sequence: 4);
        harness.Raw.Seed(raw);

        EventTrace? trace = await harness.History.TraceRawEventAsync(raw.Id, CancellationToken.None);

        Assert.NotNull(trace);
        Assert.Equal(raw.Id, Assert.Single(trace.RawEvents).Id);
        Assert.Null(trace.LogicalEvent);
        Assert.Null(trace.WorkflowExecution);
        Assert.Empty(trace.Actions);
    }

    [Fact]
    public async Task RecentQueriesReturnNewestFirst()
    {
        Harness harness = new();
        WatchId watchId = WatchId.New();
        DurableFilesystemEvent first = Raw(watchId, sequence: 1);
        DurableFilesystemEvent second = Raw(watchId, sequence: 2);
        harness.Raw.Seed(first, second);

        IReadOnlyList<DurableFilesystemEvent> recent = await harness.History.GetRecentRawEventsAsync(10, CancellationToken.None);

        Assert.Equal(new[] { second.Id, first.Id }, recent.Select(e => e.Id).ToArray());
    }

    private static DurableFilesystemEvent Raw(WatchId watchId, long sequence)
    {
        return new DurableFilesystemEvent(
            sequence,
            FilesystemEventId.New(),
            watchId,
            FilesystemEventKind.FileCreated,
            @"C:\Incoming\order.csv",
            null,
            Now,
            Now,
            DurableFilesystemEventStatus.Processed,
            1,
            null);
    }

    private static LogicalFilesystemEvent Logical(WatchId watchId, FilesystemEventId rawEventId)
    {
        LogicalFilesystemEventId id = LogicalFilesystemEventId.New();
        return new LogicalFilesystemEvent(
            id,
            rawEventId,
            watchId,
            FilesystemEventKind.FileCreated,
            @"C:\Incoming\order.csv",
            null,
            Now,
            Now,
            LogicalFilesystemEventStatus.Dispatched,
            @"C:\INCOMING\ORDER.CSV",
            id.ToString());
    }

    private static WorkflowExecutionState Execution(WatchId watchId, LogicalFilesystemEventId logicalEventId)
    {
        WorkflowExecutionId id = WorkflowExecutionId.New();
        return new WorkflowExecutionState(
            id,
            WorkflowId.New(),
            watchId,
            logicalEventId,
            ExecutionStatus.Succeeded,
            Now,
            Now,
            Now,
            Now,
            0,
            null,
            null);
    }

    private static ActionExecutionState Action(WorkflowExecutionId executionId)
    {
        return new ActionExecutionState(
            ActionExecutionId.New(),
            executionId,
            WorkflowActionId.New(),
            ExecutionStatus.Succeeded,
            Now,
            Now,
            Now,
            Now,
            1,
            null,
            "Copied",
            null);
    }

    private sealed class Harness
    {
        public InMemoryFilesystemEventStore Raw { get; } = new();

        public InMemoryLogicalFilesystemEventStore Logical { get; } = new();

        public InMemoryWorkflowExecutionStore Workflows { get; } = new();

        public LocalHistoryService History { get; }

        public Harness()
        {
            History = new LocalHistoryService(Workflows, Raw, Logical, new EmptyAuditStore());
        }
    }

    private sealed class EmptyAuditStore : IAuditEventStore
    {
        public Task AppendAsync(AuditEvent auditEvent, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<IReadOnlyList<AuditEvent>> GetRecentAsync(int limit, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<AuditEvent>>(Array.Empty<AuditEvent>());
    }
}
