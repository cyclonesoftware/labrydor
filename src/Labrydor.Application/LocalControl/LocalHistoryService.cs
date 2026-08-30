using Labrydor.Application.Events;
using Labrydor.Application.History;
using Labrydor.Application.Persistence;
using Labrydor.Application.Workflows;
using Labrydor.Domain.Events;

namespace Labrydor.Application.LocalControl;

/// <summary>
/// Read-only local history: recent raw and logical events, workflow executions, audit log, and traces
/// that join raw event → logical event → workflow → action.
/// </summary>
public sealed class LocalHistoryService : IEventHistoryReader, IExecutionHistoryReader
{
    private readonly IWorkflowExecutionStore _workflowStore;
    private readonly IFilesystemEventStore _eventStore;
    private readonly ILogicalFilesystemEventStore _logicalEventStore;
    private readonly IAuditEventStore _auditStore;

    public LocalHistoryService(
        IWorkflowExecutionStore workflowStore,
        IFilesystemEventStore eventStore,
        ILogicalFilesystemEventStore logicalEventStore,
        IAuditEventStore auditStore)
    {
        _workflowStore = workflowStore ?? throw new ArgumentNullException(nameof(workflowStore));
        _eventStore = eventStore ?? throw new ArgumentNullException(nameof(eventStore));
        _logicalEventStore = logicalEventStore ?? throw new ArgumentNullException(nameof(logicalEventStore));
        _auditStore = auditStore ?? throw new ArgumentNullException(nameof(auditStore));
    }

    public Task<IReadOnlyList<WorkflowExecutionState>> GetRecentWorkflowsAsync(int limit, CancellationToken cancellationToken)
        => _workflowStore.GetRecentWorkflowExecutionsAsync(Clamp(limit), cancellationToken);

    public Task<IReadOnlyList<WorkflowExecutionState>> GetRecentAsync(int limit, CancellationToken cancellationToken)
        => GetRecentWorkflowsAsync(limit, cancellationToken);

    public Task<FilesystemEventStoreSummary> GetEventSummaryAsync(CancellationToken cancellationToken)
        => _eventStore.GetSummaryAsync(cancellationToken);

    public Task<IReadOnlyList<AuditEvent>> GetRecentAuditAsync(int limit, CancellationToken cancellationToken)
        => _auditStore.GetRecentAsync(Clamp(limit), cancellationToken);

    public Task<IReadOnlyList<DurableFilesystemEvent>> GetRecentRawEventsAsync(int limit, CancellationToken cancellationToken)
        => _eventStore.GetRecentAsync(Clamp(limit), cancellationToken);

    public Task<IReadOnlyList<LogicalFilesystemEvent>> GetRecentLogicalEventsAsync(int limit, CancellationToken cancellationToken)
        => _logicalEventStore.GetRecentAsync(Clamp(limit), cancellationToken);

    public async Task<WorkflowExecutionDetail?> GetDetailAsync(
        WorkflowExecutionId executionId,
        CancellationToken cancellationToken)
    {
        WorkflowExecutionState? execution = await _workflowStore
            .GetWorkflowExecutionAsync(executionId, cancellationToken)
            .ConfigureAwait(false);

        if (execution is null)
        {
            return null;
        }

        IReadOnlyList<ActionExecutionState> actions = await _workflowStore
            .GetActionExecutionsAsync(executionId, cancellationToken)
            .ConfigureAwait(false);

        return new WorkflowExecutionDetail(execution, actions);
    }

    public Task<EventTrace?> TraceRawEventAsync(FilesystemEventId rawEventId, CancellationToken cancellationToken)
        => TraceFromRawAsync(rawEventId, cancellationToken);

    public Task<EventTrace?> TraceLogicalEventAsync(LogicalFilesystemEventId logicalEventId, CancellationToken cancellationToken)
        => TraceFromLogicalAsync(logicalEventId, cancellationToken);

    public async Task<EventTrace?> TraceWorkflowExecutionAsync(
        WorkflowExecutionId executionId,
        CancellationToken cancellationToken)
    {
        WorkflowExecutionState? execution = await _workflowStore
            .GetWorkflowExecutionAsync(executionId, cancellationToken)
            .ConfigureAwait(false);

        if (execution is null)
        {
            return null;
        }

        return await TraceFromLogicalAsync(execution.LogicalEventId, cancellationToken, execution).ConfigureAwait(false);
    }

    private async Task<EventTrace?> TraceFromRawAsync(FilesystemEventId rawEventId, CancellationToken cancellationToken)
    {
        DurableFilesystemEvent? rawEvent = await _eventStore.GetAsync(rawEventId, cancellationToken).ConfigureAwait(false);
        if (rawEvent is null)
        {
            return null;
        }

        LogicalFilesystemEvent? logicalEvent = await _logicalEventStore
            .GetBySourceRawEventIdAsync(rawEventId, cancellationToken)
            .ConfigureAwait(false);

        if (logicalEvent is null)
        {
            return new EventTrace(new[] { rawEvent }, LogicalEvent: null, WorkflowExecution: null, Array.Empty<ActionExecutionState>());
        }

        return await AssembleTraceAsync(logicalEvent, cancellationToken, execution: null).ConfigureAwait(false);
    }

    private async Task<EventTrace?> TraceFromLogicalAsync(
        LogicalFilesystemEventId logicalEventId,
        CancellationToken cancellationToken,
        WorkflowExecutionState? execution = null)
    {
        LogicalFilesystemEvent? logicalEvent = await _logicalEventStore
            .GetAsync(logicalEventId, cancellationToken)
            .ConfigureAwait(false);

        if (logicalEvent is null)
        {
            return null;
        }

        return await AssembleTraceAsync(logicalEvent, cancellationToken, execution).ConfigureAwait(false);
    }

    private async Task<EventTrace> AssembleTraceAsync(
        LogicalFilesystemEvent logicalEvent,
        CancellationToken cancellationToken,
        WorkflowExecutionState? execution)
    {
        IReadOnlyList<FilesystemEventId> sourceIds = await _logicalEventStore
            .GetSourceRawEventIdsAsync(logicalEvent.Id, cancellationToken)
            .ConfigureAwait(false);

        List<DurableFilesystemEvent> rawEvents = new(sourceIds.Count);
        foreach (FilesystemEventId sourceId in sourceIds)
        {
            DurableFilesystemEvent? rawEvent = await _eventStore.GetAsync(sourceId, cancellationToken).ConfigureAwait(false);
            if (rawEvent is not null)
            {
                rawEvents.Add(rawEvent);
            }
        }

        execution ??= await _workflowStore
            .GetByLogicalEventIdAsync(logicalEvent.Id, cancellationToken)
            .ConfigureAwait(false);

        IReadOnlyList<ActionExecutionState> actions = execution is null
            ? Array.Empty<ActionExecutionState>()
            : await _workflowStore.GetActionExecutionsAsync(execution.Id, cancellationToken).ConfigureAwait(false);

        return new EventTrace(rawEvents, logicalEvent, execution, actions);
    }

    private static int Clamp(int limit) => limit switch
    {
        < 1 => 50,
        > 500 => 500,
        _ => limit
    };
}
