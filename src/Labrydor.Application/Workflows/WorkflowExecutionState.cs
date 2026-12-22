using Labrydor.Application.Events;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Workflows;

public sealed record WorkflowExecutionDefinitionSnapshot(
    WorkflowDefinition Workflow,
    string WatchRootPath);

public sealed record WorkflowExecutionState(
    WorkflowExecutionId Id,
    WorkflowId WorkflowId,
    WatchId WatchId,
    LogicalFilesystemEventId LogicalEventId,
    ExecutionStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    int RetryCount,
    DateTimeOffset? NextRetryAtUtc,
    string? LastError,
    WorkflowExecutionDefinitionSnapshot? DefinitionSnapshot = null);
