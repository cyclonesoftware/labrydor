namespace Labrydor.Application.Monitoring;

/// <summary>
/// The only surface a monitoring provider is allowed to push to. Providers enqueue raw
/// filesystem changes and report continuity here; all correlation, rule evaluation, and
/// workflow scheduling happens downstream, off the notification thread.
/// </summary>
public interface IRawFilesystemEventSink
{
    Task EnqueueAsync(RawFilesystemChange change, CancellationToken cancellationToken);

    Task ReportContinuityAsync(MonitorContinuityReport report, CancellationToken cancellationToken);
}
