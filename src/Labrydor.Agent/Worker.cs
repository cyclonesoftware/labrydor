using Labrydor.Application.Events;
using Labrydor.Application.Runtime;
using Labrydor.Domain.Nodes;

namespace Labrydor.Agent;

public sealed class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IFilesystemEventStore _eventStore;
    private readonly FilesystemEventQueueProcessor _queueProcessor;
    private readonly LabrydorRuntimeInfo _runtimeInfo;
    private readonly int _batchSize;
    private readonly TimeSpan _processingInterval;

    public Worker(
        ILogger<Worker> logger,
        IFilesystemEventStore eventStore,
        FilesystemEventQueueProcessor queueProcessor,
        IConfiguration configuration,
        LabrydorRuntimeInfo runtimeInfo)
    {
        _logger = logger;
        _eventStore = eventStore;
        _queueProcessor = queueProcessor;
        _runtimeInfo = runtimeInfo;
        _batchSize = ReadPositiveInt(configuration, "QueueProcessing:BatchSize", 25);
        _processingInterval = TimeSpan.FromSeconds(
            ReadPositiveInt(configuration, "QueueProcessing:IntervalSeconds", 5));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        LabrydorRuntimeSnapshot snapshot = _runtimeInfo.CreateSnapshot(
            Environment.MachineName,
            NodeComponent.LocalAgent,
            OperationalStatus.Healthy);

        _logger.LogInformation(
            "Labrydor Agent {Version} started on node {NodeName} with status {Status}",
            snapshot.Version,
            snapshot.NodeName,
            snapshot.Status);

        await _eventStore.InitializeAsync(stoppingToken).ConfigureAwait(false);

        FilesystemEventStoreSummary summary = await _eventStore
            .GetSummaryAsync(stoppingToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Filesystem event store initialized with {PendingCount} pending, {ProcessedCount} processed, and {FailedCount} failed events",
            summary.PendingCount,
            summary.ProcessedCount,
            summary.FailedCount);

        while (!stoppingToken.IsCancellationRequested)
        {
            FilesystemEventProcessingResult result = await _queueProcessor
                .ProcessNextBatchAsync(_batchSize, stoppingToken)
                .ConfigureAwait(false);

            if (result.ClaimedCount > 0)
            {
                _logger.LogInformation(
                    "Processed filesystem event batch with {ClaimedCount} claimed, {ProcessedCount} processed, and {FailedCount} failed events",
                    result.ClaimedCount,
                    result.ProcessedCount,
                    result.FailedCount);
            }

            _logger.LogDebug(
                "Labrydor Agent heartbeat for node {NodeName} at {ObservedAtUtc}",
                snapshot.NodeName,
                _runtimeInfo.CreateSnapshot(snapshot.NodeName, snapshot.Components, snapshot.Status).ObservedAtUtc);

            await Task.Delay(_processingInterval, stoppingToken).ConfigureAwait(false);
        }
    }

    private static int ReadPositiveInt(
        IConfiguration configuration,
        string key,
        int defaultValue)
    {
        string? configuredValue = configuration[key];

        if (string.IsNullOrWhiteSpace(configuredValue))
        {
            return defaultValue;
        }

        if (!int.TryParse(configuredValue, out int value) || value <= 0)
        {
            throw new InvalidOperationException($"Configuration value '{key}' must be a positive integer.");
        }

        return value;
    }
}
