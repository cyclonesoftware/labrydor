using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Workflows;

public sealed record ActionExecutionState(
    ActionExecutionId Id,
    WorkflowExecutionId WorkflowExecutionId,
    WorkflowActionId ActionId,
    ExecutionStatus Status,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? StartedAtUtc,
    DateTimeOffset? CompletedAtUtc,
    int Attempt,
    DateTimeOffset? NextRetryAtUtc,
    string? ResultCode,
    string? Error);
