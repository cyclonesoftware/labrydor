using Labrydor.Application.Configuration;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Events;

public sealed class LogicalFilesystemEventReadinessProcessor
{
    private readonly ILogicalFilesystemEventStore _logicalEventStore;
    private readonly FileReadinessEvaluator _readinessEvaluator;
    private readonly IEffectiveConfigurationReader? _configurationReader;

    public LogicalFilesystemEventReadinessProcessor(
        ILogicalFilesystemEventStore logicalEventStore,
        FileReadinessEvaluator readinessEvaluator,
        IEffectiveConfigurationReader? configurationReader = null)
    {
        _logicalEventStore = logicalEventStore;
        _readinessEvaluator = readinessEvaluator;
        _configurationReader = configurationReader;
    }

    public async Task<LogicalFilesystemEventReadinessResult> ProcessDueAsync(
        DateTimeOffset dueAtUtc,
        int batchSize,
        CancellationToken cancellationToken)
    {
        if (batchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(batchSize), batchSize, "Batch size must be greater than zero.");
        }

        IReadOnlyList<LogicalFilesystemEvent> dueEvents = await _logicalEventStore
            .GetPendingReadyCandidatesAsync(dueAtUtc, batchSize, cancellationToken)
            .ConfigureAwait(false);

        EffectiveConfiguration? configuration = dueEvents.Count > 0 && _configurationReader is not null
            ? await _configurationReader.ReadAsync(cancellationToken).ConfigureAwait(false)
            : null;

        int readyCount = 0;
        int deferredCount = 0;
        int failedCount = 0;

        foreach (LogicalFilesystemEvent logicalEvent in dueEvents)
        {
            try
            {
                bool? requireExclusiveAccessOverride = ResolveExclusiveAccessOverride(configuration, logicalEvent);
                FileReadinessEvaluation evaluation = await _readinessEvaluator
                    .EvaluateAsync(logicalEvent, cancellationToken, requireExclusiveAccessOverride)
                    .ConfigureAwait(false);

                if (evaluation.IsReady)
                {
                    await _logicalEventStore
                        .MarkReadyAsync(logicalEvent.Id, evaluation.CheckedAtUtc, cancellationToken)
                        .ConfigureAwait(false);
                    readyCount++;
                    continue;
                }

                await _logicalEventStore
                    .UpsertAsync(logicalEvent with
                    {
                        ReadyAtUtc = evaluation.NextCheckAtUtc,
                        ReadinessCheckedAtUtc = evaluation.CheckedAtUtc,
                        ReadinessObservedLength = evaluation.ObservedLength,
                        ReadinessObservedLastWriteUtc = evaluation.ObservedLastWriteAtUtc,
                        ReadinessAttempts = logicalEvent.ReadinessAttempts + 1,
                        ReadinessLastError = evaluation.Reason
                    }, cancellationToken)
                    .ConfigureAwait(false);
                deferredCount++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                await _logicalEventStore
                    .MarkFailedAsync(logicalEvent.Id, exception.Message, cancellationToken)
                    .ConfigureAwait(false);
                failedCount++;
            }
        }

        return new LogicalFilesystemEventReadinessResult(
            dueEvents.Count,
            readyCount,
            deferredCount,
            failedCount);
    }

    private static bool? ResolveExclusiveAccessOverride(
        EffectiveConfiguration? configuration,
        LogicalFilesystemEvent logicalEvent)
    {
        WatchDefinition? watch = configuration?.Watches
            .FirstOrDefault(candidate => candidate.Id == logicalEvent.WatchId);

        return watch is not null && watch.EventKinds.RequiresExclusiveAccess(logicalEvent.Kind)
            ? true
            : null;
    }
}
