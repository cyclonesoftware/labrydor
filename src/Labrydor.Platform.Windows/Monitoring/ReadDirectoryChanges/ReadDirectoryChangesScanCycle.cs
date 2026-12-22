using Labrydor.Application.Monitoring;
using Labrydor.Application.Monitoring.Polling;
using Labrydor.Application.Time;
using Labrydor.Domain.Watches;

namespace Labrydor.Platform.Windows.Monitoring.ReadDirectoryChanges;

internal sealed class ReadDirectoryChangesScanCycle : IAsyncDisposable
{
    internal const string ProviderName = "ReadDirectoryChangesW";

    private readonly MonitorTarget _target;
    private readonly IRawFilesystemEventSink _sink;
    private readonly IReadDirectoryChangesReaderFactory _readerFactory;
    private readonly ReadDirectoryChangesMonitorOptions _options;
    private readonly IClock _clock;
    private readonly IDirectorySnapshotStore? _snapshotStore;

    private IReadDirectoryChangesReader? _reader;
    private MonitorContinuityStatus _continuity = MonitorContinuityStatus.Unknown;
    private long _observedEventCount;
    private DateTimeOffset? _lastEventAtUtc;
    private string? _faultReason;
    private bool _catchUpCompleted;

    internal ReadDirectoryChangesScanCycle(
        MonitorTarget target,
        IRawFilesystemEventSink sink,
        IReadDirectoryChangesReaderFactory readerFactory,
        ReadDirectoryChangesMonitorOptions options,
        IClock clock,
        IDirectorySnapshotStore? snapshotStore = null)
    {
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _readerFactory = readerFactory ?? throw new ArgumentNullException(nameof(readerFactory));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _snapshotStore = snapshotStore;
        _options.Validate();
    }

    internal async Task<int> ExecuteAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            IReadDirectoryChangesReader reader = EnsureReader();
            if (!_catchUpCompleted)
            {
                await CatchUpFromSnapshotAsync(cancellationToken).ConfigureAwait(false);
                _catchUpCompleted = true;
            }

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
                _target.EventKinds.ExpandForMonitoring());

            foreach (RawFilesystemChange change in changes)
            {
                await _sink.EnqueueAsync(change, cancellationToken).ConfigureAwait(false);
                _observedEventCount++;
                _lastEventAtUtc = change.ObservedAtUtc;
            }

            if (changes.Count > 0 && _snapshotStore is not null)
            {
                await SaveCurrentSnapshotAsync(cancellationToken).ConfigureAwait(false);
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

    private async Task CatchUpFromSnapshotAsync(CancellationToken cancellationToken)
    {
        if (_snapshotStore is null || !Directory.Exists(_target.RootPath))
        {
            return;
        }

        DateTimeOffset observedAtUtc = _clock.UtcNow;
        DirectorySnapshot current = CaptureSnapshot(observedAtUtc, cancellationToken);
        DirectorySnapshotLoad load = await _snapshotStore.LoadAsync(_target.WatchId, cancellationToken).ConfigureAwait(false);

        switch (load.Status)
        {
            case DirectorySnapshotLoadStatus.NotFound:
                await _snapshotStore.SaveAsync(current, cancellationToken).ConfigureAwait(false);
                break;

            case DirectorySnapshotLoadStatus.Incompatible:
                await _snapshotStore.SaveAsync(current, cancellationToken).ConfigureAwait(false);
                await ReportLostAsync(
                    $"Persisted ReadDirectoryChangesW snapshot for watch '{_target.WatchId}' was incompatible; baseline was rebuilt and reconciliation is required.",
                    cancellationToken).ConfigureAwait(false);
                break;

            case DirectorySnapshotLoadStatus.Loaded:
                IReadOnlyList<RawFilesystemChange> changes = DirectorySnapshotDiffer.Diff(
                    _target.WatchId,
                    load.Snapshot!,
                    current,
                    observedAtUtc);

                foreach (RawFilesystemChange change in changes)
                {
                    if (_target.EventKinds.Count > 0 && !_target.EventKinds.Contains(change.Kind))
                    {
                        continue;
                    }

                    await _sink.EnqueueAsync(change, cancellationToken).ConfigureAwait(false);
                    _observedEventCount++;
                    _lastEventAtUtc = observedAtUtc;
                }

                await _snapshotStore.SaveAsync(current, cancellationToken).ConfigureAwait(false);
                break;
        }
    }

    private async Task SaveCurrentSnapshotAsync(CancellationToken cancellationToken)
    {
        if (_snapshotStore is null || !Directory.Exists(_target.RootPath))
        {
            return;
        }

        DirectorySnapshot current = CaptureSnapshot(_clock.UtcNow, cancellationToken);
        await _snapshotStore.SaveAsync(current, cancellationToken).ConfigureAwait(false);
    }

    private DirectorySnapshot CaptureSnapshot(DateTimeOffset observedAtUtc, CancellationToken cancellationToken)
    {
        List<DirectorySnapshotEntry> entries = new();
        EnumerationOptions enumerationOptions = new()
        {
            RecurseSubdirectories = _options.IncludeSubdirectories,
            IgnoreInaccessible = true,
            AttributesToSkip = FileAttributes.ReparsePoint
        };

        foreach (string path in Directory.EnumerateFileSystemEntries(_target.RootPath, "*", enumerationOptions))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReparsePoint) != 0)
                {
                    continue;
                }

                if ((attributes & FileAttributes.Directory) != 0)
                {
                    DirectoryInfo dirInfo = new(path);
                    entries.Add(new DirectorySnapshotEntry(path, IsDirectory: true, 0L, new DateTimeOffset(dirInfo.LastWriteTimeUtc, TimeSpan.Zero)));
                }
                else
                {
                    FileInfo fileInfo = new(path);
                    entries.Add(new DirectorySnapshotEntry(path, IsDirectory: false, fileInfo.Length, new DateTimeOffset(fileInfo.LastWriteTimeUtc, TimeSpan.Zero)));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
            }
        }

        return DirectorySnapshot.Create(_target.WatchId, observedAtUtc, entries);
    }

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
