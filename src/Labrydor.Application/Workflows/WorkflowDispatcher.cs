using Labrydor.Application.Configuration;
using Labrydor.Application.Events;
using Labrydor.Application.Time;
using Labrydor.Application.Watches.Filtering;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Watches;

namespace Labrydor.Application.Workflows;

/// <summary>
/// Converts ready logical events into durable workflow executions, applying the watch filters as the
/// eligibility gate. Excluded events become <see cref="LogicalFilesystemEventStatus.Filtered"/>; a
/// filter that cannot be evaluated fails the event visibly rather than dropping it. Dispatch is
/// idempotent: an event that already has an execution is simply marked dispatched, so a crash between
/// creating the execution and marking the event never produces a duplicate execution.
/// </summary>
public sealed class WorkflowDispatcher
{
    private readonly ILogicalFilesystemEventStore _logicalEventStore;
    private readonly IWorkflowExecutionStore _workflowExecutionStore;
    private readonly IEffectiveConfigurationReader _configurationReader;
    private readonly IWatchFilterEvaluator _filterEvaluator;
    private readonly IClock _clock;
    private readonly WorkflowSchedulerOptions _options;

    public WorkflowDispatcher(
        ILogicalFilesystemEventStore logicalEventStore,
        IWorkflowExecutionStore workflowExecutionStore,
        IEffectiveConfigurationReader configurationReader,
        IWatchFilterEvaluator filterEvaluator,
        IClock clock,
        WorkflowSchedulerOptions options)
    {
        _logicalEventStore = logicalEventStore ?? throw new ArgumentNullException(nameof(logicalEventStore));
        _workflowExecutionStore = workflowExecutionStore ?? throw new ArgumentNullException(nameof(workflowExecutionStore));
        _configurationReader = configurationReader ?? throw new ArgumentNullException(nameof(configurationReader));
        _filterEvaluator = filterEvaluator ?? throw new ArgumentNullException(nameof(filterEvaluator));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public async Task<WorkflowDispatchResult> DispatchDueAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<LogicalFilesystemEvent> ready = await _logicalEventStore
            .GetReadyForDispatchAsync(_options.DispatchBatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (ready.Count == 0)
        {
            return new WorkflowDispatchResult(0, 0, 0, 0, 0);
        }

        EffectiveConfiguration configuration = await _configurationReader
            .ReadAsync(cancellationToken)
            .ConfigureAwait(false);

        int dispatched = 0;
        int filtered = 0;
        int skipped = 0;
        int failed = 0;

        foreach (LogicalFilesystemEvent logicalEvent in ready)
        {
            cancellationToken.ThrowIfCancellationRequested();

            WatchDefinition? watch = configuration.Watches
                .FirstOrDefault(candidate => candidate.Id == logicalEvent.WatchId);

            if (watch is null)
            {
                await _logicalEventStore
                    .MarkFilteredAsync(logicalEvent.Id, "No matching watch in the active configuration.", cancellationToken)
                    .ConfigureAwait(false);
                filtered++;
                continue;
            }

            if (watch.WorkflowId is null)
            {
                await _logicalEventStore
                    .MarkFilteredAsync(logicalEvent.Id, "Watch has no workflow to trigger.", cancellationToken)
                    .ConfigureAwait(false);
                filtered++;
                continue;
            }

            WatchFilterCandidate candidate = WatchFilterCandidate.Create(
                watch.RootPath,
                logicalEvent.Path,
                logicalEvent.ReadinessObservedLength,
                logicalEvent.ReadinessObservedLastWriteUtc);

            WatchFilterDecision decision = _filterEvaluator.Evaluate(watch.Filters, candidate, _clock.UtcNow);

            switch (decision.Outcome)
            {
                case WatchFilterOutcome.Excluded:
                    await _logicalEventStore
                        .MarkFilteredAsync(logicalEvent.Id, decision.Reason, cancellationToken)
                        .ConfigureAwait(false);
                    filtered++;
                    continue;

                case WatchFilterOutcome.Error:
                    await _logicalEventStore
                        .MarkFailedAsync(logicalEvent.Id, $"Filter evaluation failed: {decision.Reason}", cancellationToken)
                        .ConfigureAwait(false);
                    failed++;
                    continue;
            }

            WorkflowDefinition? workflow = configuration.Workflows
                .FirstOrDefault(candidateWorkflow => candidateWorkflow.Id == watch.WorkflowId);

            if (workflow is null)
            {
                await _logicalEventStore
                    .MarkFailedAsync(logicalEvent.Id, "Referenced workflow is not in the active configuration.", cancellationToken)
                    .ConfigureAwait(false);
                failed++;
                continue;
            }

            if (await _workflowExecutionStore.ExistsForLogicalEventAsync(logicalEvent.Id, cancellationToken).ConfigureAwait(false))
            {
                await _logicalEventStore.MarkDispatchedAsync(logicalEvent.Id, cancellationToken).ConfigureAwait(false);
                skipped++;
                continue;
            }

            await CreateExecutionAsync(workflow, watch.Id, logicalEvent, cancellationToken).ConfigureAwait(false);
            await _logicalEventStore.MarkDispatchedAsync(logicalEvent.Id, cancellationToken).ConfigureAwait(false);
            dispatched++;
        }

        return new WorkflowDispatchResult(ready.Count, dispatched, filtered, skipped, failed);
    }

    private async Task CreateExecutionAsync(
        WorkflowDefinition workflow,
        WatchId watchId,
        LogicalFilesystemEvent logicalEvent,
        CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.UtcNow;
        WorkflowExecutionId executionId = WorkflowExecutionId.New();

        WorkflowExecutionState execution = new(
            executionId,
            workflow.Id,
            watchId,
            logicalEvent.Id,
            ExecutionStatus.Pending,
            now,
            now,
            StartedAtUtc: null,
            CompletedAtUtc: null,
            RetryCount: 0,
            NextRetryAtUtc: null,
            LastError: null);

        await _workflowExecutionStore.UpsertWorkflowExecutionAsync(execution, cancellationToken).ConfigureAwait(false);

        foreach (WorkflowActionDefinition action in workflow.Actions.OrderBy(action => action.Order))
        {
            ActionExecutionState actionExecution = new(
                ActionExecutionId.New(),
                executionId,
                action.Id,
                ExecutionStatus.Pending,
                now,
                now,
                StartedAtUtc: null,
                CompletedAtUtc: null,
                Attempt: 0,
                NextRetryAtUtc: null,
                ResultCode: null,
                Error: null);

            await _workflowExecutionStore.UpsertActionExecutionAsync(actionExecution, cancellationToken).ConfigureAwait(false);
        }
    }
}
