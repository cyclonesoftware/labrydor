namespace Labrydor.Domain.Watches;

public enum WatchState
{
    Unknown = 0,
    Healthy = 1,
    Warning = 2,
    Failed = 3,
    Offline = 4,
    Reconciling = 5,
    Paused = 6,
    Disabled = 7
}
