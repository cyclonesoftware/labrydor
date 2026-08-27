namespace Labrydor.Application.Events;

public enum DurableFilesystemEventStatus
{
    Pending = 1,
    Processing = 2,
    Processed = 3,
    Failed = 4
}
