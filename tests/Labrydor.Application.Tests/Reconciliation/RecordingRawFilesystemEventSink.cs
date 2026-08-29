using Labrydor.Application.Monitoring;

namespace Labrydor.Application.Tests.Reconciliation;

/// <summary>
/// Records the raw changes reconciliation enqueues as recovered events so they can be asserted
/// without a durable queue.
/// </summary>
internal sealed class RecordingRawFilesystemEventSink : IRawFilesystemEventSink
{
    public List<RawFilesystemChange> Enqueued { get; } = new();

    public List<MonitorContinuityReport> Continuity { get; } = new();

    public Task EnqueueAsync(RawFilesystemChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);
        Enqueued.Add(change);
        return Task.CompletedTask;
    }

    public Task ReportContinuityAsync(MonitorContinuityReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);
        Continuity.Add(report);
        return Task.CompletedTask;
    }
}
