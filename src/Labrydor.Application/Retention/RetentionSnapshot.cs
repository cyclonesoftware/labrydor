namespace Labrydor.Application.Retention;

public sealed record RetentionSnapshot(
    long RawEventCount,
    DateTimeOffset? OldestRawEventUtc,
    long LogicalEventCount,
    DateTimeOffset? OldestLogicalEventUtc,
    long WorkflowExecutionCount,
    DateTimeOffset? OldestWorkflowExecutionUtc,
    long ActionExecutionCount,
    DateTimeOffset? OldestActionExecutionUtc,
    long AuditEventCount,
    DateTimeOffset? OldestAuditEventUtc,
    long DatabaseBytes,
    long WalBytes,
    DateTimeOffset? LastRunAtUtc,
    DateTimeOffset? LastVacuumAtUtc);
