using Labrydor.Application.Time;

namespace Labrydor.Application.Retention;

public sealed class HistoryRetentionService
{
    private readonly IHistoryRetentionStore _store;
    private readonly IClock _clock;
    private readonly DataRetentionOptions _options;

    public HistoryRetentionService(
        IHistoryRetentionStore store,
        IClock clock,
        DataRetentionOptions options)
    {
        _store = store ?? throw new ArgumentNullException(nameof(store));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _options.Validate();
    }

    public async Task<RetentionBatchResult> RunOnceAsync(CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            return new RetentionBatchResult(0, 0, 0, 0, 0);
        }

        RetentionBatchResult total = new(0, 0, 0, 0, 0);
        for (int batch = 0; batch < _options.MaxBatchesPerRun; batch++)
        {
            RetentionBatchResult current = await _store
                .PruneBatchAsync(_clock.UtcNow, _options, cancellationToken)
                .ConfigureAwait(false);
            total += current;

            if (!current.ReachedBatchLimit(_options.BatchSize))
            {
                break;
            }

            if (_options.BatchDelayMilliseconds > 0)
            {
                await Task.Delay(_options.BatchDelayMilliseconds, cancellationToken).ConfigureAwait(false);
            }
        }

        await _store
            .MaintainStorageAsync(_clock.UtcNow, _options.IncrementalVacuumPages, cancellationToken)
            .ConfigureAwait(false);
        return total;
    }
}
