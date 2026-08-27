namespace Labrydor.Application.Events;

public enum LogicalFilesystemEventStatus
{
    Pending = 1,
    Ready = 2,
    Processed = 3,
    Failed = 4
}
