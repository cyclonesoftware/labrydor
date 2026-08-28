using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Time;

namespace Labrydor.Infrastructure.Monitoring.Polling;

/// <summary>
/// The deterministic core of the polling provider: one scan → diff → enqueue → checkpoint
/// cycle, plus the continuity and health state that a scan updates. It performs no timing of
/// its own, so it can be driven directly and repeatably. The session wraps it in an interval
/// loop.
///
/// A missing prior snapshot is a cold start (baseline only, continuous). An incompatible
/// snapshot is lost state: the baseline is rebuilt and lost continuity is reported so
/// reconciliation runs rather than the cycle silently succeeding.
/// </summary>
public sealed class PollingScanCycle
{
    private readonly string _providerName;
    private readonly MonitorTarget _target;
    private readonly IRawFilesystemEventSink _sink;
    private readonly IDirectorySnapshotStore _snapshotStore;
    private readonly PollingMonitorOptions _options;
    private readonly IClock _clock;

    private MonitorContinuityStatus _continuity = MonitorContinuityStatus.Unknown;
    private MonitorContinuityStatus _lastReportedContinuity = MonitorContinuityStatus.Continuous;
    private long _observedEventCount;
    private DateTimeOffset? _lastEventAtUtc;
    private string? _faultReason;

    public PollingScanCycle(
        string providerName,
        MonitorTarget target,
        IRawFilesystemEventSink sink,
        IDirectorySnapshotStore snapshotStore,
        PollingMonitorOptions options,
        IClock clock)
    {
        if (string.IsNullOrWhiteSpace(providerName))
        {
            throw new ArgumentException("Provider name must not be blank.", nameof(providerName));
        }

        _providerName = providerName;
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _snapshotStore = snapshotStore ?? throw new ArgumentNullException(nameof(snapshotStore));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
    }

    public async Task<PollCycleOutcome> ExecuteAsync(CancellationToken cancellationToken)
    {
        DateTimeOffset observedAtUtc = _clock.UtcNow;

        DirectoryScanResult scan = DirectoryScanner.Scan(
            _target.RootPath,
            _options.Recursive,
            _options.MaxEntries,
            cancellationToken);

        if (!scan.RootExists)
        {
            await SetContinuityAsync(
                MonitorContinuityStatus.Degraded,
                $"Watch root '{_target.RootPath}' is not currently available.",
                observedAtUtc,
                cancellationToken).ConfigureAwait(false);
            return new PollCycleOutcome(MonitorContinuityStatus.Degraded, 0, BaselineEstablished: false);
        }

        if (scan.Bounded)
        {
            await SetContinuityAsync(
                MonitorContinuityStatus.Degraded,
                $"Watch root '{_target.RootPath}' exceeded the scan bound of {_options.MaxEntries} entries.",
                observedAtUtc,
                cancellationToken).ConfigureAwait(false);
            return new PollCycleOutcome(MonitorContinuityStatus.Degraded, 0, BaselineEstablished: false);
        }

        DirectorySnapshot current = DirectorySnapshot.Create(_target.WatchId, observedAtUtc, scan.Entries);
        DirectorySnapshotLoad load = await _snapshotStore.LoadAsync(_target.WatchId, cancellationToken).ConfigureAwait(false);

        switch (load.Status)
        {
            case DirectorySnapshotLoadStatus.NotFound:
                await _snapshotStore.SaveAsync(current, cancellationToken).ConfigureAwait(false);
                await SetContinuityAsync(MonitorContinuityStatus.Continuous, null, observedAtUtc, cancellationToken)
                    .ConfigureAwait(false);
                return new PollCycleOutcome(MonitorContinuityStatus.Continuous, 0, BaselineEstablished: true);

            case DirectorySnapshotLoadStatus.Incompatible:
                await _snapshotStore.SaveAsync(current, cancellationToken).ConfigureAwait(false);
                await SetContinuityAsync(
                    MonitorContinuityStatus.Lost,
                    $"Persisted snapshot for watch '{_target.WatchId}' was incompatible; baseline was rebuilt and reconciliation is required.",
                    observedAtUtc,
                    cancellationToken).ConfigureAwait(false);
                return new PollCycleOutcome(MonitorContinuityStatus.Lost, 0, BaselineEstablished: true);

            case DirectorySnapshotLoadStatus.Loaded:
            default:
                IReadOnlyList<RawFilesystemChange> changes = DirectorySnapshotDiffer.Diff(
                    _target.WatchId,
                    load.Snapshot!,
                    current,
                    observedAtUtc);

                foreach (RawFilesystemChange change in changes)
                {
                    await _sink.EnqueueAsync(change, cancellationToken).ConfigureAwait(false);
                    _observedEventCount++;
                    _lastEventAtUtc = observedAtUtc;
                }

                await _snapshotStore.SaveAsync(current, cancellationToken).ConfigureAwait(false);
                await SetContinuityAsync(MonitorContinuityStatus.Continuous, null, observedAtUtc, cancellationToken)
                    .ConfigureAwait(false);
                return new PollCycleOutcome(MonitorContinuityStatus.Continuous, changes.Count, BaselineEstablished: false);
        }
    }

    public MonitorHealthSnapshot BuildHealthSnapshot(MonitorSessionState state)
        => new(
            _target.WatchId,
            _providerName,
            state,
            _continuity,
            _observedEventCount,
            _lastEventAtUtc,
            _faultReason,
            _clock.UtcNow);

    /// <summary>Records an unexpected loop failure in health without aborting monitoring.</summary>
    public void RecordFault(string reason)
    {
        _faultReason = reason;
        _continuity = MonitorContinuityStatus.Degraded;
    }

    private async Task SetContinuityAsync(
        MonitorContinuityStatus status,
        string? reason,
        DateTimeOffset observedAtUtc,
        CancellationToken cancellationToken)
    {
        _continuity = status;
        _faultReason = status == MonitorContinuityStatus.Continuous ? null : reason;

        bool shouldReport = status != MonitorContinuityStatus.Continuous
            || _lastReportedContinuity != MonitorContinuityStatus.Continuous;

        if (shouldReport)
        {
            _lastReportedContinuity = status;
            await _sink.ReportContinuityAsync(
                new MonitorContinuityReport(_target.WatchId, status, reason, observedAtUtc),
                cancellationToken).ConfigureAwait(false);
        }
    }
}
