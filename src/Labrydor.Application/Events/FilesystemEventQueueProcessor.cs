namespace Labrydor.Application.Events;

public sealed class FilesystemEventQueueProcessor
{
    private readonly IFilesystemEventStore _eventStore;
    private readonly IFilesystemEventHandler _eventHandler;

    public FilesystemEventQueueProcessor(
        IFilesystemEventStore eventStore,
        IFilesystemEventHandler eventHandler)
    {
        _eventStore = eventStore;
        _eventHandler = eventHandler;
    }

    public async Task<FilesystemEventProcessingResult> ProcessNextBatchAsync(
        int batchSize,
        CancellationToken cancellationToken)
    {
        if (batchSize <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(batchSize), batchSize, "Batch size must be greater than zero.");
        }

        IReadOnlyList<DurableFilesystemEvent> claimedEvents = await _eventStore
            .ClaimPendingAsync(batchSize, cancellationToken)
            .ConfigureAwait(false);

        int processedCount = 0;
        int failedCount = 0;

        foreach (DurableFilesystemEvent claimedEvent in claimedEvents)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await _eventHandler.HandleAsync(claimedEvent, cancellationToken).ConfigureAwait(false);
                await _eventStore.MarkProcessedAsync(claimedEvent.Id, cancellationToken).ConfigureAwait(false);
                processedCount++;
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                await _eventStore
                    .MarkFailedAsync(claimedEvent.Id, exception.Message, cancellationToken)
                    .ConfigureAwait(false);
                failedCount++;
            }
        }

        return new FilesystemEventProcessingResult(
            claimedEvents.Count,
            processedCount,
            failedCount);
    }
}
