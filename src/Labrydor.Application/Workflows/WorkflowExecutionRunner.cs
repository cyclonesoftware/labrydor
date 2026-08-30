using Labrydor.Application.Configuration;
using Labrydor.Application.Events;
using Labrydor.Application.Observability;
using Labrydor.Application.Snmp;
using Labrydor.Application.Time;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Labrydor.Application.Workflows;

/// <summary>
/// Advances runnable workflow executions by running their actions in order, each with a timeout and a
/// retry policy, and records structured results. Progress is durable per action, so a restart resumes
/// at the first not-yet-succeeded action rather than repeating completed ones. Concurrency is bounded
/// agent-wide and per action kind, so an event storm cannot spawn unbounded work.
/// </summary>
public sealed class WorkflowExecutionRunner
{
    private readonly IWorkflowExecutionStore _executionStore;
    private readonly ILogicalFilesystemEventStore _logicalEventStore;
    private readonly IEffectiveConfigurationReader _configurationReader;
    private readonly WorkflowActionExecutorRegistry _executorRegistry;
    private readonly KeyedConcurrencyLimiter _actionLimiter;
    private readonly IClock _clock;
    private readonly WorkflowSchedulerOptions _options;
    private readonly ILogger<WorkflowExecutionRunner> _logger;
    private readonly ISnmpTrapSender _trapSender;

    public WorkflowExecutionRunner(
        IWorkflowExecutionStore executionStore,
        ILogicalFilesystemEventStore logicalEventStore,
        IEffectiveConfigurationReader configurationReader,
        WorkflowActionExecutorRegistry executorRegistry,
        KeyedConcurrencyLimiter actionLimiter,
        IClock clock,
        WorkflowSchedulerOptions options,
        ILogger<WorkflowExecutionRunner>? logger = null,
        ISnmpTrapSender? trapSender = null)
    {
        _executionStore = executionStore ?? throw new ArgumentNullException(nameof(executionStore));
        _logicalEventStore = logicalEventStore ?? throw new ArgumentNullException(nameof(logicalEventStore));
        _configurationReader = configurationReader ?? throw new ArgumentNullException(nameof(configurationReader));
        _executorRegistry = executorRegistry ?? throw new ArgumentNullException(nameof(executorRegistry));
        _actionLimiter = actionLimiter ?? throw new ArgumentNullException(nameof(actionLimiter));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? NullLogger<WorkflowExecutionRunner>.Instance;
        _trapSender = trapSender ?? new NoOpSnmpTrapSender();
    }

    public async Task<WorkflowRunResult> RunDueAsync(CancellationToken cancellationToken)
    {
        IReadOnlyList<WorkflowExecutionState> runnable = await _executionStore
            .GetRunnableWorkflowExecutionsAsync(_clock.UtcNow, _options.RunBatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (runnable.Count == 0)
        {
            return new WorkflowRunResult(0, 0, 0, 0);
        }

        EffectiveConfiguration configuration = await _configurationReader
            .ReadAsync(cancellationToken)
            .ConfigureAwait(false);

        int succeeded = 0;
        int failed = 0;
        int waiting = 0;

        ParallelOptions parallelOptions = new()
        {
            MaxDegreeOfParallelism = Math.Max(1, _options.MaxConcurrentWorkflows),
            CancellationToken = cancellationToken
        };

        await Parallel.ForEachAsync(runnable, parallelOptions, async (execution, token) =>
        {
            RunStepOutcome outcome = await RunExecutionAsync(execution, configuration, token).ConfigureAwait(false);

            switch (outcome)
            {
                case RunStepOutcome.Succeeded:
                    Interlocked.Increment(ref succeeded);
                    break;
                case RunStepOutcome.Failed:
                    Interlocked.Increment(ref failed);
                    break;
                case RunStepOutcome.WaitingForRetry:
                    Interlocked.Increment(ref waiting);
                    break;
            }
        }).ConfigureAwait(false);

        return new WorkflowRunResult(runnable.Count, succeeded, failed, waiting);
    }

    private async Task<RunStepOutcome> RunExecutionAsync(
        WorkflowExecutionState execution,
        EffectiveConfiguration configuration,
        CancellationToken cancellationToken)
    {
        WorkflowDefinition? workflow = configuration.Workflows
            .FirstOrDefault(candidate => candidate.Id == execution.WorkflowId);

        if (workflow is null)
        {
            await FailExecutionAsync(execution, "Workflow is not in the active configuration.", cancellationToken).ConfigureAwait(false);
            return RunStepOutcome.Failed;
        }

        WatchDefinition? watch = configuration.Watches
            .FirstOrDefault(candidate => candidate.Id == execution.WatchId);

        if (watch is null)
        {
            await FailExecutionAsync(execution, "Watch is not in the active configuration.", cancellationToken).ConfigureAwait(false);
            return RunStepOutcome.Failed;
        }

        LogicalFilesystemEvent? trigger = await _logicalEventStore
            .GetAsync(execution.LogicalEventId, cancellationToken)
            .ConfigureAwait(false);

        if (trigger is null)
        {
            await FailExecutionAsync(execution, "Triggering logical event is missing.", cancellationToken).ConfigureAwait(false);
            return RunStepOutcome.Failed;
        }

        using IDisposable? executionScope = _logger.BeginScope(CorrelationScope.ForWorkflow(execution, trigger));
        _logger.LogInformation(
            "Running workflow execution {WorkflowExecutionId} for workflow {WorkflowId} watch {WatchId} logical event {LogicalEventId} (correlation {CorrelationId}) path {Path}",
            execution.Id,
            execution.WorkflowId,
            execution.WatchId,
            execution.LogicalEventId,
            trigger.CorrelationId,
            trigger.Path);

        await MarkExecutionRunningAsync(execution, cancellationToken).ConfigureAwait(false);

        IReadOnlyList<ActionExecutionState> actionStates = await _executionStore
            .GetActionExecutionsAsync(execution.Id, cancellationToken)
            .ConfigureAwait(false);

        foreach (WorkflowActionDefinition actionDefinition in workflow.Actions.OrderBy(action => action.Order))
        {
            ActionExecutionState? state = actionStates.FirstOrDefault(candidate => candidate.ActionId == actionDefinition.Id);

            if (state is null)
            {
                await FailExecutionAsync(execution, $"Action execution state for '{actionDefinition.Name}' is missing.", cancellationToken).ConfigureAwait(false);
                return RunStepOutcome.Failed;
            }

            if (state.Status == ExecutionStatus.Succeeded)
            {
                continue;
            }

            int attempt = state.Attempt + 1;
            WorkflowActionContext context = new(
                execution.Id,
                workflow.Id,
                watch.Id,
                watch.RootPath,
                actionDefinition,
                trigger,
                attempt);

            using IDisposable? actionScope = _logger.BeginScope(CorrelationScope.ForAction(context, state.Id));
            _logger.LogInformation(
                "Executing action {ActionId} ({ActionKind}) attempt {Attempt} for workflow execution {WorkflowExecutionId} logical event {LogicalEventId} path {Path}",
                context.Action.Id,
                context.Action.Kind,
                attempt,
                context.ExecutionId,
                context.TriggerEvent.Id,
                context.TriggerEvent.Path);

            WorkflowActionResult result = await ExecuteActionAsync(state, context, cancellationToken).ConfigureAwait(false);
            DateTimeOffset now = _clock.UtcNow;

            if (result.IsSuccess)
            {
                _logger.LogInformation(
                    "Action {ActionId} succeeded with {ResultCode} for workflow execution {WorkflowExecutionId} logical event {LogicalEventId}",
                    context.Action.Id,
                    result.ResultCode,
                    context.ExecutionId,
                    context.TriggerEvent.Id);
                await UpsertActionAsync(state, ExecutionStatus.Succeeded, attempt, now, null, result, cancellationToken).ConfigureAwait(false);
                continue;
            }

            bool retryable = result.Outcome == WorkflowActionOutcome.RetryableFailure
                && attempt < _options.Retry.MaxAttempts;

            if (retryable)
            {
                DateTimeOffset nextRetry = now + RetryDelayCalculator.CalculateDelay(_options.Retry, attempt);
                await UpsertActionAsync(state, ExecutionStatus.WaitingForRetry, attempt, nextRetry, nextRetry, result, cancellationToken).ConfigureAwait(false);
                await UpsertExecutionAsync(execution, ExecutionStatus.WaitingForRetry, attempt, nextRetry, completedAtUtc: null, DescribeFailure(actionDefinition, result), cancellationToken).ConfigureAwait(false);
                return RunStepOutcome.WaitingForRetry;
            }

            string failure = DescribeFailure(actionDefinition, result);
            _logger.LogWarning(
                "Action {ActionId} failed with {ResultCode} for workflow execution {WorkflowExecutionId} logical event {LogicalEventId} path {Path}: {Error}",
                context.Action.Id,
                result.ResultCode,
                context.ExecutionId,
                context.TriggerEvent.Id,
                context.TriggerEvent.Path,
                result.Message);
            await UpsertActionAsync(state, ExecutionStatus.Failed, attempt, now, null, result, cancellationToken).ConfigureAwait(false);
            await UpsertExecutionAsync(execution, ExecutionStatus.Failed, execution.RetryCount, nextRetryAtUtc: null, completedAtUtc: now, failure, cancellationToken).ConfigureAwait(false);
            await TrySendFailureTrapsAsync(context, failure, cancellationToken).ConfigureAwait(false);
            return RunStepOutcome.Failed;
        }

        _logger.LogInformation(
            "Workflow execution {WorkflowExecutionId} succeeded for logical event {LogicalEventId} (correlation {CorrelationId})",
            execution.Id,
            execution.LogicalEventId,
            trigger.CorrelationId);
        await UpsertExecutionAsync(execution, ExecutionStatus.Succeeded, execution.RetryCount, nextRetryAtUtc: null, completedAtUtc: _clock.UtcNow, lastError: null, cancellationToken).ConfigureAwait(false);
        return RunStepOutcome.Succeeded;
    }

    private async Task<WorkflowActionResult> ExecuteActionAsync(
        ActionExecutionState state,
        WorkflowActionContext context,
        CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.UtcNow;
        await UpsertActionAsync(state, ExecutionStatus.Running, context.Attempt, now, nextRetryAtUtc: null, result: null, cancellationToken).ConfigureAwait(false);

        IWorkflowActionExecutor? executor = _executorRegistry.Resolve(context.Action.Kind);

        if (executor is null)
        {
            return WorkflowActionResult.Permanent("NoExecutor", $"No executor is registered for action kind '{context.Action.Kind}'.");
        }

        using CancellationTokenSource timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutCts.CancelAfter(_options.ActionTimeout);

        try
        {
            using IDisposable _ = await _actionLimiter
                .AcquireAsync($"action:{context.Action.Kind}", _options.ConcurrencyLimitFor(context.Action.Kind), timeoutCts.Token)
                .ConfigureAwait(false);

            return await executor.ExecuteAsync(context, timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Agent shutdown: propagate so the loop stops rather than recording a spurious failure.
            throw;
        }
        catch (OperationCanceledException)
        {
            return WorkflowActionResult.Retryable("TimedOut", $"Action exceeded the {_options.ActionTimeout.TotalSeconds:0}s timeout.");
        }
        catch (Exception exception)
        {
            return WorkflowActionResult.Retryable("Faulted", exception.Message);
        }
    }

    private async Task MarkExecutionRunningAsync(WorkflowExecutionState execution, CancellationToken cancellationToken)
    {
        if (execution.Status == ExecutionStatus.Running && execution.StartedAtUtc is not null)
        {
            return;
        }

        DateTimeOffset now = _clock.UtcNow;
        await _executionStore.UpsertWorkflowExecutionAsync(
            execution with
            {
                Status = ExecutionStatus.Running,
                StartedAtUtc = execution.StartedAtUtc ?? now,
                UpdatedAtUtc = now,
                NextRetryAtUtc = null
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task UpsertExecutionAsync(
        WorkflowExecutionState execution,
        ExecutionStatus status,
        int retryCount,
        DateTimeOffset? nextRetryAtUtc,
        DateTimeOffset? completedAtUtc,
        string? lastError,
        CancellationToken cancellationToken)
    {
        DateTimeOffset now = _clock.UtcNow;
        await _executionStore.UpsertWorkflowExecutionAsync(
            execution with
            {
                Status = status,
                UpdatedAtUtc = now,
                StartedAtUtc = execution.StartedAtUtc ?? now,
                CompletedAtUtc = completedAtUtc,
                RetryCount = retryCount,
                NextRetryAtUtc = nextRetryAtUtc,
                LastError = lastError
            },
            cancellationToken).ConfigureAwait(false);
    }

    private Task FailExecutionAsync(WorkflowExecutionState execution, string error, CancellationToken cancellationToken)
        => UpsertExecutionAsync(execution, ExecutionStatus.Failed, execution.RetryCount, nextRetryAtUtc: null, completedAtUtc: _clock.UtcNow, error, cancellationToken);

    private async Task UpsertActionAsync(
        ActionExecutionState state,
        ExecutionStatus status,
        int attempt,
        DateTimeOffset timestamp,
        DateTimeOffset? nextRetryAtUtc,
        WorkflowActionResult? result,
        CancellationToken cancellationToken)
    {
        bool terminalOrWaiting = status is ExecutionStatus.Succeeded or ExecutionStatus.Failed or ExecutionStatus.WaitingForRetry;

        await _executionStore.UpsertActionExecutionAsync(
            state with
            {
                Status = status,
                UpdatedAtUtc = timestamp,
                StartedAtUtc = state.StartedAtUtc ?? timestamp,
                CompletedAtUtc = status is ExecutionStatus.Succeeded or ExecutionStatus.Failed ? timestamp : state.CompletedAtUtc,
                Attempt = attempt,
                NextRetryAtUtc = nextRetryAtUtc,
                ResultCode = result?.ResultCode ?? (terminalOrWaiting ? state.ResultCode : null),
                Error = result is { IsSuccess: false } ? result.Message ?? result.ResultCode : (status == ExecutionStatus.Succeeded ? null : state.Error)
            },
            cancellationToken).ConfigureAwait(false);
    }

    private async Task TrySendFailureTrapsAsync(
        WorkflowActionContext context,
        string error,
        CancellationToken cancellationToken)
    {
        try
        {
            string nodeName = Environment.MachineName;
            await _trapSender
                .SendAsync(LabrydorTrapFactory.ActionFailed(nodeName, context, error), cancellationToken)
                .ConfigureAwait(false);
            await _trapSender
                .SendAsync(
                    LabrydorTrapFactory.WorkflowFailed(
                        nodeName,
                        context.WatchId.ToString(),
                        context.WorkflowId.ToString(),
                        context.Action.Id.ToString(),
                        context.TriggerEvent.Path,
                        error,
                        context.TriggerEvent.CorrelationId),
                    cancellationToken)
                .ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            _logger.LogWarning(
                exception,
                "Failed to send SNMP failure trap for workflow execution {WorkflowExecutionId} action {ActionId}",
                context.ExecutionId,
                context.Action.Id);
        }
    }

    private static string DescribeFailure(WorkflowActionDefinition action, WorkflowActionResult result)
        => $"Action '{action.Name}' ({action.Kind}) {result.ResultCode}: {result.Message}";

    private enum RunStepOutcome
    {
        Succeeded,
        Failed,
        WaitingForRetry
    }
}
