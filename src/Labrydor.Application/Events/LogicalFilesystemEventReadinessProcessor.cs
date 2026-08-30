namespace Labrydor.Application.Events;

public sealed class LogicalFilesystemEventReadinessProcessor
{
    private readonly ILogicalFilesystemEventStore _logicalEventStore;
    private readonly FileReadinessEvaluator _readinessEvaluator;

    public LogicalFilesystemEventReadinessProcessor(
        ILogicalFilesystemEventStore logicalEventStore,
        FileReadinessEvaluator readinessEvaluator)
    {
        _logicalEventStore = logicalEventStore;
        _readinessEvaluator = readinessEvaluator;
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

        int readyCount = 0;
        int deferredCount = 0;
        int failedCount = 0;

        foreach (LogicalFilesystemEvent logicalEvent in dueEvents)
        {
            try
            {
                FileReadinessEvaluation evaluation = await _readinessEvaluator
                    .EvaluateAsync(logicalEvent, cancellationToken)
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
}
