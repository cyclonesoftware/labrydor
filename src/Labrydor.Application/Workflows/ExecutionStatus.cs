namespace Labrydor.Application.Workflows;

public enum ExecutionStatus
{
    Pending = 1,
    Running = 2,
    Succeeded = 3,
    Failed = 4,
    Canceled = 5,
    WaitingForRetry = 6
}
