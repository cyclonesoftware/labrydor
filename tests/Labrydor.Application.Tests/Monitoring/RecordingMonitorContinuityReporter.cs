using Labrydor.Application.Monitoring;

namespace Labrydor.Application.Tests.Monitoring;

internal sealed class RecordingMonitorContinuityReporter : IMonitorContinuityReporter
{
    public List<MonitorContinuityReport> Reports { get; } = new();

    public Task ReportAsync(MonitorContinuityReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        Reports.Add(report);
        return Task.CompletedTask;
    }
}
