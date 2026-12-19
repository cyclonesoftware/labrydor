using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Workflows.Actions;

/// <summary>
/// Executes one kind of workflow action. Implementations receive a stable token for the current
/// logical attempt. Replay-safe executors should make repeated calls with that token converge on the
/// same effect or propagate it to a receiver that can deduplicate. Implementations must honor the
/// cancellation token and translate expected failures into a structured result.
/// </summary>
public interface IWorkflowActionExecutor
{
    WorkflowActionKind Kind { get; }

    Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken);
}
