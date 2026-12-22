using Labrydor.Application.Events;
using Labrydor.Application.History;
using Labrydor.Application.Workflows;

namespace Labrydor.Application.Tests.Workflows;

internal sealed class InMemoryWorkflowExecutionStore : IWorkflowExecutionStore
{
    public Dictionary<WorkflowExecutionId, WorkflowExecutionState> Workflows { get; } = new();

    public Dictionary<ActionExecutionId, ActionExecutionState> Actions { get; } = new();

    public bool ThrowOnNextSucceededActionUpsert { get; set; }

    public Task CreateWorkflowExecutionAsync(
        WorkflowExecutionState execution,
        IReadOnlyList<ActionExecutionState> actions,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(execution);
        ArgumentNullException.ThrowIfNull(actions);

        Workflows[execution.Id] = execution;
        foreach (ActionExecutionState action in actions)
        {
            Actions[action.Id] = action;
        }

        return Task.CompletedTask;
    }

    public Task UpsertWorkflowExecutionAsync(WorkflowExecutionState execution, CancellationToken cancellationToken)
    {
        Workflows[execution.Id] = execution;
        return Task.CompletedTask;
    }

    public Task<WorkflowExecutionState?> GetWorkflowExecutionAsync(
        WorkflowExecutionId executionId,
        CancellationToken cancellationToken)
        => Task.FromResult(Workflows.TryGetValue(executionId, out WorkflowExecutionState? state) ? state : null);

    public Task<IReadOnlyList<WorkflowExecutionState>> GetRunnableWorkflowExecutionsAsync(
        DateTimeOffset dueAtUtc,
        int limit,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<WorkflowExecutionState> runnable = Workflows.Values
            .Where(execution => execution.Status is ExecutionStatus.Pending or ExecutionStatus.Running
                || (execution.Status == ExecutionStatus.WaitingForRetry
                    && execution.NextRetryAtUtc is { } next
                    && next <= dueAtUtc))
            .OrderBy(execution => execution.CreatedAtUtc)
            .Take(limit)
            .ToList();

        return Task.FromResult(runnable);
    }

    public Task<int> RecoverOrphanedExecutionsAsync(
        DateTimeOffset recoveredAtUtc,
        CancellationToken cancellationToken)
    {
        List<WorkflowExecutionId> orphaned = Workflows.Values
            .Where(execution => execution.Status == ExecutionStatus.Running)
            .Select(execution => execution.Id)
            .ToList();

        foreach (WorkflowExecutionId id in orphaned)
        {
            Workflows[id] = Workflows[id] with
            {
                Status = ExecutionStatus.Pending,
                UpdatedAtUtc = recoveredAtUtc,
                NextRetryAtUtc = null
            };
        }

        return Task.FromResult(orphaned.Count);
    }

    public Task<bool> ExistsForLogicalEventAsync(
        LogicalFilesystemEventId logicalEventId,
        CancellationToken cancellationToken)
        => Task.FromResult(Workflows.Values.Any(execution => execution.LogicalEventId == logicalEventId));

    public Task<IReadOnlyList<WorkflowExecutionState>> GetRecentWorkflowExecutionsAsync(
        int limit,
        CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<WorkflowExecutionState>>(
            Workflows.Values.OrderByDescending(execution => execution.UpdatedAtUtc).Take(limit).ToList());

    public Task<HistoryPage<WorkflowExecutionState>> QueryWorkflowExecutionsAsync(
        WorkflowExecutionHistoryQuery query,
        CancellationToken cancellationToken)
    {
        IEnumerable<WorkflowExecutionState> filtered = Workflows.Values;
        if (query.WatchId is { } watchId)
        {
            filtered = filtered.Where(e => e.WatchId == watchId);
        }

        if (query.Status is { } status)
        {
            filtered = filtered.Where(e => e.Status == status);
        }

        if (query.FromUtc is { } fromUtc)
        {
            filtered = filtered.Where(e => e.UpdatedAtUtc >= fromUtc);
        }

        if (query.ToUtc is { } toUtc)
        {
            filtered = filtered.Where(e => e.UpdatedAtUtc <= toUtc);
        }

        int page = Math.Max(1, query.Page);
        int pageSize = Math.Clamp(query.PageSize, 1, 500);
        List<WorkflowExecutionState> items = filtered
            .OrderByDescending(e => e.UpdatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize + 1)
            .ToList();
        bool hasMore = items.Count > pageSize;
        if (hasMore)
        {
            items.RemoveAt(items.Count - 1);
        }

        return Task.FromResult(new HistoryPage<WorkflowExecutionState>(items, page, pageSize, hasMore));
    }

    public Task UpsertActionExecutionAsync(ActionExecutionState execution, CancellationToken cancellationToken)
    {
        if (ThrowOnNextSucceededActionUpsert && execution.Status == ExecutionStatus.Succeeded)
        {
            ThrowOnNextSucceededActionUpsert = false;
            throw new InvalidOperationException("Injected crash after the action effect.");
        }

        Actions[execution.Id] = execution;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<ActionExecutionState>> GetActionExecutionsAsync(
        WorkflowExecutionId workflowExecutionId,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<ActionExecutionState> actions = Actions.Values
            .Where(action => action.WorkflowExecutionId == workflowExecutionId)
            .OrderBy(action => action.CreatedAtUtc)
            .ThenBy(action => action.Id.ToString(), StringComparer.Ordinal)
            .ToList();

        return Task.FromResult(actions);
    }

    public Task<WorkflowExecutionState?> GetByLogicalEventIdAsync(
        LogicalFilesystemEventId logicalEventId,
        CancellationToken cancellationToken)
        => Task.FromResult(
            Workflows.Values
                .Where(execution => execution.LogicalEventId == logicalEventId)
                .OrderByDescending(execution => execution.CreatedAtUtc)
                .FirstOrDefault());

    public Task<WorkflowExecutionStoreSummary> GetSummaryAsync(CancellationToken cancellationToken)
    {
        long Count(ExecutionStatus status) => Workflows.Values.Count(execution => execution.Status == status);

        return Task.FromResult(new WorkflowExecutionStoreSummary(
            Count(ExecutionStatus.Pending),
            Count(ExecutionStatus.Running),
            Count(ExecutionStatus.Succeeded),
            Count(ExecutionStatus.Failed),
            Count(ExecutionStatus.WaitingForRetry),
            Actions.Values.Count(action => action.Status == ExecutionStatus.Succeeded),
            Actions.Values.Count(action => action.Status == ExecutionStatus.Failed)));
    }
}
