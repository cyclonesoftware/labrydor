using Labrydor.Application.Workflows;

namespace Labrydor.Application.History;

/// <summary>Read-only local workflow and action execution history.</summary>
public interface IExecutionHistoryReader
{
    Task<IReadOnlyList<WorkflowExecutionState>> GetRecentAsync(int limit, CancellationToken cancellationToken);

    Task<HistoryPage<WorkflowExecutionState>> QueryWorkflowExecutionsAsync(
        WorkflowExecutionHistoryQuery query,
        CancellationToken cancellationToken);

    Task<WorkflowExecutionDetail?> GetDetailAsync(WorkflowExecutionId executionId, CancellationToken cancellationToken);

    Task<EventTrace?> TraceWorkflowExecutionAsync(WorkflowExecutionId executionId, CancellationToken cancellationToken);
}
