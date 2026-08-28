using Labrydor.Application.Events;

namespace Labrydor.Application.Monitoring;

/// <summary>
/// The default <see cref="IRawFilesystemEventSink"/>. It normalizes raw provider changes
/// into the durable raw-event queue and forwards continuity reports to the configured
/// reporter. Providers depend only on the sink abstraction, so the underlying store and
/// continuity handling remain swappable.
/// </summary>
public sealed class DurableRawFilesystemEventSink : IRawFilesystemEventSink
{
    private readonly IFilesystemEventStore _eventStore;
    private readonly IMonitorContinuityReporter _continuityReporter;

    public DurableRawFilesystemEventSink(
        IFilesystemEventStore eventStore,
        IMonitorContinuityReporter continuityReporter)
    {
        _eventStore = eventStore ?? throw new ArgumentNullException(nameof(eventStore));
        _continuityReporter = continuityReporter ?? throw new ArgumentNullException(nameof(continuityReporter));
    }

    public async Task EnqueueAsync(RawFilesystemChange change, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(change);

        NewFilesystemEvent filesystemEvent = RawFilesystemEventAdapter.ToNewFilesystemEvent(change);
        await _eventStore.EnqueueAsync(filesystemEvent, cancellationToken).ConfigureAwait(false);
    }

    public async Task ReportContinuityAsync(MonitorContinuityReport report, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(report);

        await _continuityReporter.ReportAsync(report, cancellationToken).ConfigureAwait(false);
    }
}
