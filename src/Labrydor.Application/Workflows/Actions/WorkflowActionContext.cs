using Labrydor.Application.Events;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Workflows.Actions;

/// <summary>
/// Everything an action executor needs for one attempt: the action definition (kind and parameters),
/// the triggering logical event, the watch root, and identifiers for correlation and auditing.
/// </summary>
public sealed record WorkflowActionContext(
    WorkflowExecutionId ExecutionId,
    WorkflowId WorkflowId,
    WatchId WatchId,
    string WatchRootPath,
    WorkflowActionDefinition Action,
    LogicalFilesystemEvent TriggerEvent,
    int Attempt,
    string AttemptToken = "",
    bool IsCrashReplay = false);
