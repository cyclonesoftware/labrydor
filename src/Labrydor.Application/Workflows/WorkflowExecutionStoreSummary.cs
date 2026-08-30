namespace Labrydor.Application.Workflows;

/// <summary>Durable counts of workflow and action executions, used by health and SNMP polling.</summary>
public sealed record WorkflowExecutionStoreSummary(
    long PendingCount,
    long RunningCount,
    long SucceededCount,
    long FailedCount,
    long WaitingForRetryCount,
    long ActionSucceededCount,
    long ActionFailedCount);
