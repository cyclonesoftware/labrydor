namespace Labrydor.Application.Monitoring;

/// <summary>
/// Selects the monitoring provider that should serve a target based on the requested mode
/// and the target's path kind (local vs network UNC).
/// </summary>
public interface IFilesystemMonitorSelector
{
    /// <summary>
    /// Returns the provider that should monitor <paramref name="target"/>.
    /// Throws <see cref="MonitorProviderNotFoundException"/> when none can serve it.
    /// </summary>
    IFilesystemMonitor Select(MonitorTarget target);
}
