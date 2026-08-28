namespace Labrydor.Application.Monitoring;

/// <summary>
/// Placeholder continuity reporter that accepts and discards reports. It is the first
/// handoff point for the future continuity-and-reconciliation pipeline.
/// </summary>
public sealed class NoOpMonitorContinuityReporter : IMonitorContinuityReporter
{
    public Task ReportAsync(MonitorContinuityReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        return Task.CompletedTask;
    }
}
