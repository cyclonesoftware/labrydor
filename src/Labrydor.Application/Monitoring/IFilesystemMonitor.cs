using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring;

/// <summary>
/// A monitoring provider for one <see cref="WatchMonitoringMode"/>. Concrete providers
/// (USN Change Journal, ReadDirectoryChangesW, polling) live in infrastructure and must not
/// leak platform-specific APIs across this contract. A provider reports whether it can serve
/// a given target and creates a session that pushes raw events and continuity to a sink.
/// </summary>
public interface IFilesystemMonitor
{
    /// <summary>A stable, human-readable provider name for health and diagnostics.</summary>
    string Name { get; }

    /// <summary>The monitoring mode this provider implements.</summary>
    WatchMonitoringMode Mode { get; }

    /// <summary>Whether this provider can monitor the supplied target (e.g. a local-only
    /// provider returns false for a UNC path).</summary>
    bool CanMonitor(MonitorTarget target);

    Task<IFilesystemMonitorSession> StartAsync(
        MonitorTarget target,
        IRawFilesystemEventSink sink,
        CancellationToken cancellationToken);
}
