using Labrydor.Application.Events;

namespace Labrydor.Application.Workflows;

public interface IWorkflowExecutionStore
{
    Task CreateWorkflowExecutionAsync(
        WorkflowExecutionState execution,
        IReadOnlyList<ActionExecutionState> actions,
        CancellationToken cancellationToken);

    Task UpsertWorkflowExecutionAsync(
        WorkflowExecutionState execution,
        CancellationToken cancellationToken);

    Task<WorkflowExecutionState?> GetWorkflowExecutionAsync(
        WorkflowExecutionId executionId,
        CancellationToken cancellationToken);

    /// <summary>
    /// Returns workflow executions that are ready to make progress: pending, already running (resumed
    /// after a restart), or waiting for a retry whose time has arrived. Oldest first.
    /// </summary>
    Task<IReadOnlyList<WorkflowExecutionState>> GetRunnableWorkflowExecutionsAsync(
        DateTimeOffset dueAtUtc,
        int limit,
        CancellationToken cancellationToken);

    /// <summary>
    /// Requeues workflow rows left running by a previous process. Running action rows retain their
    /// attempt token and effect marker so the runner can apply the action kind's crash-replay policy.
    /// </summary>
    Task<int> RecoverOrphanedExecutionsAsync(
        DateTimeOffset recoveredAtUtc,
        CancellationToken cancellationToken);

    /// <summary>True when a workflow execution already exists for the logical event (dispatch dedup).</summary>
    Task<bool> ExistsForLogicalEventAsync(
        LogicalFilesystemEventId logicalEventId,
        CancellationToken cancellationToken);

    /// <summary>Returns the most recently updated workflow executions, newest first, for local history.</summary>
    Task<IReadOnlyList<WorkflowExecutionState>> GetRecentWorkflowExecutionsAsync(
        int limit,
        CancellationToken cancellationToken);

    Task<History.HistoryPage<WorkflowExecutionState>> QueryWorkflowExecutionsAsync(
        History.WorkflowExecutionHistoryQuery query,
        CancellationToken cancellationToken);

    Task UpsertActionExecutionAsync(
        ActionExecutionState execution,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ActionExecutionState>> GetActionExecutionsAsync(
        WorkflowExecutionId workflowExecutionId,
        CancellationToken cancellationToken);

    /// <summary>Returns the workflow execution created for a logical event, if dispatch has happened.</summary>
    Task<WorkflowExecutionState?> GetByLogicalEventIdAsync(
        LogicalFilesystemEventId logicalEventId,
        CancellationToken cancellationToken);

    Task<WorkflowExecutionStoreSummary> GetSummaryAsync(CancellationToken cancellationToken);
}
