using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Tests.Workflows;

/// <summary>
/// Configurable action executor for engine tests. The behavior receives the attempt number so a test
/// can, for example, fail the first attempt and succeed the second.
/// </summary>
internal sealed class FakeWorkflowActionExecutor : IWorkflowActionExecutor
{
    private readonly Func<WorkflowActionContext, CancellationToken, Task<WorkflowActionResult>> _behavior;

    public FakeWorkflowActionExecutor(
        WorkflowActionKind kind,
        Func<WorkflowActionContext, CancellationToken, Task<WorkflowActionResult>> behavior)
    {
        Kind = kind;
        _behavior = behavior;
    }

    public WorkflowActionKind Kind { get; }

    public List<int> Attempts { get; } = new();

    public List<string> AttemptTokens { get; } = new();

    public Task<WorkflowActionResult> ExecuteAsync(WorkflowActionContext context, CancellationToken cancellationToken)
    {
        Attempts.Add(context.Attempt);
        AttemptTokens.Add(context.AttemptToken);
        return _behavior(context, cancellationToken);
    }

    public static FakeWorkflowActionExecutor Always(WorkflowActionKind kind, WorkflowActionResult result)
        => new(kind, (_, _) => Task.FromResult(result));
}
