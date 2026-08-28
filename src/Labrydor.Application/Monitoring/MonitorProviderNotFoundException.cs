using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring;

/// <summary>
/// Raised when no registered <see cref="IFilesystemMonitor"/> can serve a monitor target,
/// either because the explicitly requested mode is unavailable or because no provider
/// supports the target's path kind.
/// </summary>
public sealed class MonitorProviderNotFoundException : Exception
{
    public MonitorProviderNotFoundException(MonitorTarget target, string message)
        : base(message)
    {
        ArgumentNullException.ThrowIfNull(target);

        WatchId = target.WatchId;
        RequestedMode = target.RequestedMode;
        PathKind = target.PathKind;
    }

    public WatchId WatchId { get; }

    public WatchMonitoringMode RequestedMode { get; }

    public MonitorPathKind PathKind { get; }
}
