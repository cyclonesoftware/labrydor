namespace Labrydor.Application.Health;

/// <summary>Stable codes for health findings so SNMP traps and tests can match without parsing messages.</summary>
public static class HealthFindingCodes
{
    public const string QueuePressureWarning = "QueuePressureWarning";
    public const string QueuePressureCritical = "QueuePressureCritical";
    public const string QueueProcessingBacklog = "QueueProcessingBacklog";
    public const string FailedEvents = "FailedEvents";
    public const string ReconciliationPending = "ReconciliationPending";
    public const string ReconciliationFailed = "ReconciliationFailed";
    public const string WatchesPaused = "WatchesPaused";
    public const string AllWatchesPaused = "AllWatchesPaused";
    public const string FailedWorkflows = "FailedWorkflows";
    public const string WorkflowsWaitingRetry = "WorkflowsWaitingRetry";
}
