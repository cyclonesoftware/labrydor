using Labrydor.Application.Events;
using Labrydor.Application.Workflows;

namespace Labrydor.Application.History;

/// <summary>
/// One correlated chain: the raw filesystem events that produced a logical event, the workflow
/// execution that logical event dispatched, and the action attempts under that execution.
/// </summary>
public sealed record EventTrace(
    IReadOnlyList<DurableFilesystemEvent> RawEvents,
    LogicalFilesystemEvent? LogicalEvent,
    WorkflowExecutionState? WorkflowExecution,
    IReadOnlyList<ActionExecutionState> Actions);
