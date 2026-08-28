namespace Labrydor.Application.Monitoring;

/// <summary>
/// Lifecycle state of a single <see cref="IFilesystemMonitorSession"/>.
/// </summary>
public enum MonitorSessionState
{
    Created = 0,
    Running = 1,
    Paused = 2,
    Stopped = 3,
    Faulted = 4
}
