namespace Labrydor.Application.Workflows;

public interface IWorkflowExecutionStore
{
    Task UpsertWorkflowExecutionAsync(
        WorkflowExecutionState execution,
        CancellationToken cancellationToken);

    Task<WorkflowExecutionState?> GetWorkflowExecutionAsync(
        WorkflowExecutionId executionId,
        CancellationToken cancellationToken);

    Task UpsertActionExecutionAsync(
        ActionExecutionState execution,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<ActionExecutionState>> GetActionExecutionsAsync(
        WorkflowExecutionId workflowExecutionId,
        CancellationToken cancellationToken);
}
