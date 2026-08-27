namespace Labrydor.Domain.Nodes;

public enum OperationalStatus
{
    Unknown = 0,
    Healthy = 1,
    Warning = 2,
    Degraded = 3,
    Failed = 4,
    Offline = 5,
    Reconciling = 6,
    Paused = 7,
    Disabled = 8
}
