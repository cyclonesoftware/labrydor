namespace Labrydor.Application.Events;

public enum LogicalFilesystemEventStatus
{
    Pending = 1,
    Ready = 2,
    Processed = 3,
    Failed = 4,

    /// <summary>Handed off to a workflow execution; no longer awaiting dispatch.</summary>
    Dispatched = 5,

    /// <summary>Evaluated against the watch filters and excluded. A terminal, visible outcome.</summary>
    Filtered = 6
}
