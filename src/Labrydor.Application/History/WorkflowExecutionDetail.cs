using Labrydor.Application.Workflows;

namespace Labrydor.Application.History;

/// <summary>A workflow execution plus its action attempts, for local history and tracing.</summary>
public sealed record WorkflowExecutionDetail(
    WorkflowExecutionState Execution,
    IReadOnlyList<ActionExecutionState> Actions);
