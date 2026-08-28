using Labrydor.Application.Monitoring;

namespace Labrydor.Infrastructure.Tests.Monitoring;

internal sealed class RecordingRawFilesystemEventSink : IRawFilesystemEventSink
{
    public List<RawFilesystemChange> Changes { get; } = new();

    public List<MonitorContinuityReport> ContinuityReports { get; } = new();

    public Task EnqueueAsync(RawFilesystemChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        Changes.Add(change);
        return Task.CompletedTask;
    }

    public Task ReportContinuityAsync(MonitorContinuityReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        ContinuityReports.Add(report);
        return Task.CompletedTask;
    }
}
