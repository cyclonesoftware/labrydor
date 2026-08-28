namespace Labrydor.Application.Monitoring;

/// <summary>
/// Receives continuity reports raised by monitoring providers. The default implementation
/// is a no-op; event-continuity detection and reconciliation build on this contract in a
/// later stage.
/// </summary>
public interface IMonitorContinuityReporter
{
    Task ReportAsync(MonitorContinuityReport report, CancellationToken cancellationToken);
}
