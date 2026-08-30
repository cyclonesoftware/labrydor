using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Workflows.Actions;

/// <summary>
/// Executes one kind of workflow action. Implementations must be side-effect-safe to re-run (the
/// engine is at-least-once across restarts), must honor the cancellation token (used for shutdown and
/// per-action timeout), and must translate failures into a structured <see cref="WorkflowActionResult"/>
/// rather than throwing for expected error conditions.
/// </summary>
public interface IWorkflowActionExecutor
{
    WorkflowActionKind Kind { get; }

    Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken);
}
