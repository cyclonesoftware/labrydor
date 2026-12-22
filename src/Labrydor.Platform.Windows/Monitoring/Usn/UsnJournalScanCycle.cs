using Labrydor.Application.Monitoring;
using Labrydor.Application.Persistence;
using Labrydor.Application.Time;
using Labrydor.Domain.Watches;

namespace Labrydor.Platform.Windows.Monitoring.Usn;

internal sealed class UsnJournalScanCycle
{
    internal const string ProviderName = "UsnJournal";
    internal const string CheckpointKind = "volume-usn-v1";

    private readonly MonitorTarget _target;
    private readonly IRawFilesystemEventSink _sink;
    private readonly ICheckpointStore _checkpointStore;
    private readonly IUsnJournalReader _reader;
    private readonly UsnJournalMonitorOptions _options;
    private readonly IClock _clock;

    private MonitorContinuityStatus _continuity = MonitorContinuityStatus.Unknown;
    private long _observedEventCount;
    private DateTimeOffset? _lastEventAtUtc;
    private string? _faultReason;

    internal UsnJournalScanCycle(
        MonitorTarget target,
        IRawFilesystemEventSink sink,
        ICheckpointStore checkpointStore,
        IUsnJournalReader reader,
        UsnJournalMonitorOptions options,
        IClock clock)
    {
        _target = target ?? throw new ArgumentNullException(nameof(target));
        _sink = sink ?? throw new ArgumentNullException(nameof(sink));
        _checkpointStore = checkpointStore ?? throw new ArgumentNullException(nameof(checkpointStore));
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options.Validate();
    }

    internal async Task<UsnJournalCycleOutcome> ExecuteAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        try
        {
            UsnJournalVolumeState volumeState = await _reader.QueryVolumeAsync(_target.RootPath, cancellationToken)
                .ConfigureAwait(false);

            MonitoringCheckpoint? storedCheckpoint = await _checkpointStore.GetAsync(
                _target.WatchId,
                ProviderName,
                CheckpointKind,
                cancellationToken).ConfigureAwait(false);

            if (storedCheckpoint is null)
            {
                await SaveCheckpointAsync(volumeState, volumeState.NextUsn, cancellationToken).ConfigureAwait(false);
                MarkContinuous();

                return new UsnJournalCycleOutcome(
                    MonitorContinuityStatus.Continuous,
                    BaselineEstablished: true,
                    AcceptedRecordCount: 0,
                    volumeState.NextUsn);
            }

            if (!UsnJournalCheckpointSerializer.TryDeserialize(
                storedCheckpoint.CheckpointValue,
                out UsnJournalCheckpoint? checkpoint) ||
                checkpoint is null)
            {
                return await ReportLostAndResetAsync(
                    volumeState,
                    "USN checkpoint could not be read.",
                    cancellationToken).ConfigureAwait(false);
            }

            if (!IsContinuous(volumeState, checkpoint, out string? reason))
            {
                return await ReportLostAndResetAsync(volumeState, reason, cancellationToken).ConfigureAwait(false);
            }

            UsnJournalReadResult readResult = await _reader.ReadChangesAsync(
                _target.RootPath,
                new UsnJournalReadRequest(
                    checkpoint.NextUsn,
                    checkpoint.JournalId,
                    _options.ReasonMask,
                    _options.BufferSize),
                cancellationToken).ConfigureAwait(false);

            int acceptedRecordCount = 0;

            foreach (UsnJournalRecord record in readResult.Records.OrderBy(record => record.Usn))
            {
                RawFilesystemChange? change = UsnJournalChangeTranslator.Translate(
                    _target.WatchId,
                    record,
                    _target.EventKinds.ExpandForMonitoring());

                if (change is null)
                {
                    continue;
                }

                await _sink.EnqueueAsync(change, cancellationToken).ConfigureAwait(false);
                acceptedRecordCount++;
                _observedEventCount++;
                _lastEventAtUtc = change.ObservedAtUtc;
            }

            await SaveCheckpointAsync(volumeState, readResult.NextUsn, cancellationToken).ConfigureAwait(false);
            MarkContinuous();

            return new UsnJournalCycleOutcome(
                MonitorContinuityStatus.Continuous,
                BaselineEstablished: false,
                acceptedRecordCount,
                readResult.NextUsn);
        }
        catch (UsnJournalContinuityException exception)
        {
            UsnJournalVolumeState volumeState = await _reader.QueryVolumeAsync(_target.RootPath, cancellationToken)
                .ConfigureAwait(false);

            return await ReportLostAndResetAsync(volumeState, exception.Message, cancellationToken).ConfigureAwait(false);
        }
        catch (UsnJournalUnavailableException exception)
        {
            _continuity = MonitorContinuityStatus.Degraded;
            _faultReason = exception.Message;

            await _sink.ReportContinuityAsync(
                new MonitorContinuityReport(
                    _target.WatchId,
                    MonitorContinuityStatus.Degraded,
                    exception.Message,
                    _clock.UtcNow),
                cancellationToken).ConfigureAwait(false);

            return new UsnJournalCycleOutcome(
                MonitorContinuityStatus.Degraded,
                BaselineEstablished: false,
                AcceptedRecordCount: 0,
                NextUsn: 0);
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

    private static bool IsContinuous(
        UsnJournalVolumeState volumeState,
        UsnJournalCheckpoint checkpoint,
        out string? reason)
    {
        reason = null;

        if (!string.Equals(volumeState.VolumePath, checkpoint.VolumePath, StringComparison.OrdinalIgnoreCase))
        {
            reason = "USN checkpoint volume identity no longer matches the watched volume.";
            return false;
        }

        if (volumeState.JournalId != checkpoint.JournalId)
        {
            reason = "USN journal identity changed.";
            return false;
        }

        if (checkpoint.NextUsn < volumeState.FirstUsn || checkpoint.NextUsn < volumeState.LowestValidUsn)
        {
            reason = "USN checkpoint is older than retained journal history.";
            return false;
        }

        if (checkpoint.NextUsn > volumeState.NextUsn)
        {
            reason = "USN checkpoint is ahead of the current journal.";
            return false;
        }

        return true;
    }

    private async Task<UsnJournalCycleOutcome> ReportLostAndResetAsync(
        UsnJournalVolumeState volumeState,
        string? reason,
        CancellationToken cancellationToken)
    {
        string reportReason = string.IsNullOrWhiteSpace(reason)
            ? "USN journal continuity was lost."
            : reason;

        _continuity = MonitorContinuityStatus.Lost;
        _faultReason = reportReason;

        await _sink.ReportContinuityAsync(
            new MonitorContinuityReport(
                _target.WatchId,
                MonitorContinuityStatus.Lost,
                reportReason,
                _clock.UtcNow),
            cancellationToken).ConfigureAwait(false);

        await SaveCheckpointAsync(volumeState, volumeState.NextUsn, cancellationToken).ConfigureAwait(false);

        return new UsnJournalCycleOutcome(
            MonitorContinuityStatus.Lost,
            BaselineEstablished: false,
            AcceptedRecordCount: 0,
            volumeState.NextUsn);
    }

    private async Task SaveCheckpointAsync(
        UsnJournalVolumeState volumeState,
        long nextUsn,
        CancellationToken cancellationToken)
    {
        UsnJournalCheckpoint checkpoint = UsnJournalCheckpoint.Create(volumeState, nextUsn);

        await _checkpointStore.UpsertAsync(
            new MonitoringCheckpoint(
                _target.WatchId,
                ProviderName,
                CheckpointKind,
                UsnJournalCheckpointSerializer.Serialize(checkpoint),
                _clock.UtcNow),
            cancellationToken).ConfigureAwait(false);
    }

    private void MarkContinuous()
    {
        _continuity = MonitorContinuityStatus.Continuous;
        _faultReason = null;
    }
}
