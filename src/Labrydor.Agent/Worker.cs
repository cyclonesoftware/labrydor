using Labrydor.Application.Events;
using Labrydor.Application.Monitoring;
using Labrydor.Application.Reconciliation;
using Labrydor.Application.Runtime;
using Labrydor.Application.Snmp;
using Labrydor.Application.Workflows;
using Labrydor.Domain.Nodes;

namespace Labrydor.Agent;

public sealed class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IFilesystemEventStore _eventStore;
    private readonly FilesystemEventQueueProcessor _queueProcessor;
    private readonly LogicalFilesystemEventReadinessProcessor _readinessProcessor;
    private readonly WorkflowDispatcher _workflowDispatcher;
    private readonly WorkflowExecutionRunner _workflowRunner;
    private readonly IWorkflowExecutionStore _workflowExecutionStore;
    private readonly WatchReconciliationCoordinator _reconciliationCoordinator;
    private readonly HealthTrapPublisher _healthTrapPublisher;
    private readonly IWatchSessionManager _watchSessions;
    private readonly LabrydorRuntimeInfo _runtimeInfo;
    private readonly int _batchSize;
    private readonly int _readinessBatchSize;
    private readonly TimeSpan _processingInterval;

    public Worker(
        ILogger<Worker> logger,
        IFilesystemEventStore eventStore,
        FilesystemEventQueueProcessor queueProcessor,
        LogicalFilesystemEventReadinessProcessor readinessProcessor,
        WorkflowDispatcher workflowDispatcher,
        WorkflowExecutionRunner workflowRunner,
        IWorkflowExecutionStore workflowExecutionStore,
        WatchReconciliationCoordinator reconciliationCoordinator,
        HealthTrapPublisher healthTrapPublisher,
        IWatchSessionManager watchSessions,
        EventCorrelationOptions eventCorrelationOptions,
        IConfiguration configuration,
        LabrydorRuntimeInfo runtimeInfo)
    {
        _logger = logger;
        _eventStore = eventStore;
        _queueProcessor = queueProcessor;
        _readinessProcessor = readinessProcessor;
        _workflowDispatcher = workflowDispatcher;
        _workflowRunner = workflowRunner;
        _workflowExecutionStore = workflowExecutionStore;
        _reconciliationCoordinator = reconciliationCoordinator;
        _healthTrapPublisher = healthTrapPublisher;
        _watchSessions = watchSessions;
        _runtimeInfo = runtimeInfo;
        _batchSize = ReadPositiveInt(configuration, "QueueProcessing:BatchSize", 25);
        _readinessBatchSize = eventCorrelationOptions.ReadinessBatchSize;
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
        int recoveredRawEvents = await _eventStore.RecoverProcessingAsync(stoppingToken).ConfigureAwait(false);
        if (recoveredRawEvents > 0)
        {
            _logger.LogWarning("Requeued {RecoveredRawEventCount} abandoned raw-event claims", recoveredRawEvents);
        }
        int recoveredExecutions = await _workflowExecutionStore
            .RecoverOrphanedExecutionsAsync(DateTimeOffset.UtcNow, stoppingToken)
            .ConfigureAwait(false);
        if (recoveredExecutions > 0)
        {
            _logger.LogWarning(
                "Recovered {RecoveredExecutionCount} orphaned workflow execution(s); running action attempts retain their idempotency tokens",
                recoveredExecutions);
        }

        await _watchSessions.ApplyActiveConfigurationAsync(stoppingToken).ConfigureAwait(false);

        FilesystemEventStoreSummary summary = await _eventStore
            .GetSummaryAsync(stoppingToken)
            .ConfigureAwait(false);

        _logger.LogInformation(
            "Filesystem event store initialized with {PendingCount} pending, {ProcessedCount} processed, and {FailedCount} failed events",
            summary.PendingCount,
            summary.ProcessedCount,
            summary.FailedCount);

        // Recover any reconciliation the Agent had outstanding before this start, so a continuity gap
        // detected before a restart is reconciled before the watch resumes normal processing.
        await RunReconciliationAsync(stoppingToken).ConfigureAwait(false);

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

            LogicalFilesystemEventReadinessResult readinessResult = await _readinessProcessor
                .ProcessDueAsync(DateTimeOffset.UtcNow, _readinessBatchSize, stoppingToken)
                .ConfigureAwait(false);

            if (readinessResult.CheckedCount > 0)
            {
                _logger.LogInformation(
                    "Checked logical event readiness with {CheckedCount} checked, {ReadyCount} ready, {DeferredCount} deferred, and {FailedCount} failed",
                    readinessResult.CheckedCount,
                    readinessResult.ReadyCount,
                    readinessResult.DeferredCount,
                    readinessResult.FailedCount);
            }

            await RunWorkflowsAsync(stoppingToken).ConfigureAwait(false);

            await RunReconciliationAsync(stoppingToken).ConfigureAwait(false);

            await _watchSessions.ApplyActiveConfigurationAsync(stoppingToken).ConfigureAwait(false);

            await _healthTrapPublisher.PublishIfChangedAsync(stoppingToken).ConfigureAwait(false);

            _logger.LogDebug(
                "Labrydor Agent heartbeat for node {NodeName} at {ObservedAtUtc}",
                snapshot.NodeName,
                _runtimeInfo.CreateSnapshot(snapshot.NodeName, snapshot.Components, snapshot.Status).ObservedAtUtc);

            await Task.Delay(_processingInterval, stoppingToken).ConfigureAwait(false);
        }
    }

    private async Task RunWorkflowsAsync(CancellationToken stoppingToken)
    {
        WorkflowDispatchResult dispatch = await _workflowDispatcher
            .DispatchDueAsync(stoppingToken)
            .ConfigureAwait(false);

        if (dispatch.Considered > 0)
        {
            _logger.LogInformation(
                "Dispatched workflows: {Considered} considered, {Dispatched} dispatched, {Filtered} filtered, {Skipped} skipped, {Failed} failed",
                dispatch.Considered,
                dispatch.Dispatched,
                dispatch.Filtered,
                dispatch.Skipped,
                dispatch.Failed);
        }

        WorkflowRunResult run = await _workflowRunner
            .RunDueAsync(stoppingToken)
            .ConfigureAwait(false);

        if (run.Advanced > 0)
        {
            _logger.LogInformation(
                "Advanced workflow executions: {Advanced} advanced, {Succeeded} succeeded, {Failed} failed, {WaitingForRetry} waiting for retry",
                run.Advanced,
                run.Succeeded,
                run.Failed,
                run.WaitingForRetry);
        }
    }

    private async Task RunReconciliationAsync(CancellationToken stoppingToken)
    {
        IReadOnlyList<ReconciliationOutcome> outcomes = await _reconciliationCoordinator
            .RunOutstandingAsync(stoppingToken)
            .ConfigureAwait(false);

        foreach (ReconciliationOutcome outcome in outcomes)
        {
            if (outcome.Result == ReconciliationResult.Failed)
            {
                _logger.LogWarning(
                    "Reconciliation for watch {WatchId} could not complete: {Reason}",
                    outcome.WatchId,
                    outcome.Reason);
                continue;
            }

            _logger.LogInformation(
                "Reconciliation for watch {WatchId} completed with {RecoveredCount} recovered events (baseline established: {BaselineEstablished})",
                outcome.WatchId,
                outcome.RecoveredEventCount,
                outcome.BaselineEstablished);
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
