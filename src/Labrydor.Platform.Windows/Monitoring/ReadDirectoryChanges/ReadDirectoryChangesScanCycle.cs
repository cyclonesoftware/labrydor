using Labrydor.Application.Monitoring;
using Labrydor.Application.Time;

namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

internal sealed class ReadDirectoryChangesScanCycle : IAsyncDisposable
{
    internal const string ProviderName = "ReadDirectoryChangesW";

    private readonly MonitorTarget _target;
    private readonly IRawFilesystemEventSink _sink;
    private readonly IReadDirectoryChangesReaderFactory _readerFactory;
    private readonly ReadDirectoryChangesMonitorOptions _options;
    private readonly IClock _clock;

    private IReadDirectoryChangesReader? _reader;
    private MonitorContinuityStatus _continuity = MonitorContinuityStatus.Unknown;
    private long _observedEventCount;
    private DateTimeOffset? _lastEventAtUtc;
    private string? _faultReason;

    internal ReadDirectoryChangesScanCycle(
        MonitorTarget target,
        IRawFilesystemEventSink sink,
        IReadDirectoryChangesReaderFactory readerFactory,
        ReadDirectoryChangesMonitorOptions options,
        IClock clock)
    {
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _readerFactory = readerFactory ?? throw new ArgumentNullException(nameof(readerFactory));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options.Validate();
    }

    internal async Task<int> ExecuteAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            IReadDirectoryChangesReader reader = EnsureReader();
            ReadDirectoryChangesReadResult result = await reader.ReadAsync(
                new ReadDirectoryChangesReadRequest(
                    _options.IncludeSubdirectories,
                    _options.NotifyFilter,
                    _options.BufferSize),
                cancellationToken).ConfigureAwait(false);

            if (result.Overflowed)
            {
                await ReportLostAsync(
                    "ReadDirectoryChangesW buffer overflowed; reconciliation is required.",
                    cancellationToken).ConfigureAwait(false);
                return 0;
            }

            IReadOnlyList<RawFilesystemChange> changes = ReadDirectoryChangesNotificationTranslator.Translate(
                _target.WatchId,
                result.Notifications,
                _target.EventKinds);

            foreach (RawFilesystemChange change in changes)
            {
                await _sink.EnqueueAsync(change, cancellationToken).ConfigureAwait(false);
                _observedEventCount++;
                _lastEventAtUtc = change.ObservedAtUtc;
            }

            MarkContinuous();
            return changes.Count;
        }
        catch (ReadDirectoryChangesOverflowException exception)
        {
            await ReportLostAsync(exception.Message, cancellationToken).ConfigureAwait(false);
            await DisposeReaderAsync().ConfigureAwait(false);
            return 0;
        }
        catch (ReadDirectoryChangesUnavailableException exception)
        {
            await ReportDegradedAsync(exception.Message, cancellationToken).ConfigureAwait(false);
            await DisposeReaderAsync().ConfigureAwait(false);
            return 0;
        }
    }

    internal MonitorHealthSnapshot BuildHealthSnapshot(MonitorSessionState state)
        => new(
            _target.WatchId,
            ProviderName,
            state,
            _continuity,
            _observedEventCount,
            _lastEventAtUtc,
            _faultReason,
            _clock.UtcNow);

    internal void RecordFault(string faultReason)
    {
        _continuity = MonitorContinuityStatus.Degraded;
        _faultReason = faultReason;
    }

    public async ValueTask DisposeAsync()
    {
        await DisposeReaderAsync().ConfigureAwait(false);
    }

    private IReadDirectoryChangesReader EnsureReader()
        => _reader ??= _readerFactory.Open(_target.RootPath);

    private async Task ReportLostAsync(
        string reason,
        CancellationToken cancellationToken)
    {
        _continuity = MonitorContinuityStatus.Lost;
        _faultReason = reason;

        await _sink.ReportContinuityAsync(
            new MonitorContinuityReport(
                _target.WatchId,
                MonitorContinuityStatus.Lost,
                reason,
                _clock.UtcNow),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task ReportDegradedAsync(
        string reason,
        CancellationToken cancellationToken)
    {
        _continuity = MonitorContinuityStatus.Degraded;
        _faultReason = reason;

        await _sink.ReportContinuityAsync(
            new MonitorContinuityReport(
                _target.WatchId,
                MonitorContinuityStatus.Degraded,
                reason,
                _clock.UtcNow),
            cancellationToken).ConfigureAwait(false);
    }

    private async Task DisposeReaderAsync()
    {
        if (_reader is null)
        {
            return;
        }

        IReadDirectoryChangesReader reader = _reader;
        _reader = null;
        await reader.DisposeAsync().ConfigureAwait(false);
    }

    private void MarkContinuous()
    {
        _continuity = MonitorContinuityStatus.Continuous;
        _faultReason = null;
    }
}
