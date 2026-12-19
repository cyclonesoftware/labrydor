using Labrydor.Application.Events;
using Labrydor.Application.Time;
using Labrydor.Application.Workflows.Actions;
using Labrydor.Domain.Configuration;
using Labrydor.Domain.Events;
using Labrydor.Domain.Watches;
using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Workflows;

public sealed record WorkflowPreviewStepResult(
    WorkflowActionId ActionId,
    string ActionName,
    WorkflowActionKind Kind,
    WorkflowActionOutcome Outcome,
    string ResultCode,
    string? Message);

public sealed record WorkflowPreviewResult(IReadOnlyList<WorkflowPreviewStepResult> Steps)
{
    public bool Succeeded => Steps.All(step => step.Outcome == WorkflowActionOutcome.Succeeded);
}

public sealed class WorkflowPreviewService
{
    private readonly WorkflowActionExecutorRegistry _executors;
    private readonly IClock _clock;
    private readonly WorkflowSchedulerOptions _options;

    public WorkflowPreviewService(
        WorkflowActionExecutorRegistry executors,
        IClock clock,
        WorkflowSchedulerOptions options)
    {
        _executors = executors ?? throw new ArgumentNullException(nameof(executors));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _options = options ?? throw new ArgumentNullException(nameof(options));
    }

    public async Task<WorkflowPreviewResult> RunOnceAsync(
        WorkflowDefinition workflow,
        WatchDefinition watch,
        string samplePath,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentNullException.ThrowIfNull(watch);
        ArgumentException.ThrowIfNullOrWhiteSpace(samplePath);

        WorkflowExecutionId executionId = WorkflowExecutionId.New();
        LogicalFilesystemEvent trigger = new(
            LogicalFilesystemEventId.New(),
            RawEventId: null,
            watch.Id,
            FilesystemEventKind.FileCreated,
            samplePath,
            PreviousPath: null,
            _clock.UtcNow,
            _clock.UtcNow,
            LogicalFilesystemEventStatus.Ready,
            CorrelationKey: samplePath,
            CorrelationId: Guid.NewGuid().ToString("N"));

        List<WorkflowPreviewStepResult> results = new();
        int attempt = 1;

        foreach (WorkflowActionDefinition action in workflow.Actions.OrderBy(action => action.Order))
        {
            IWorkflowActionExecutor? executor = _executors.Resolve(action.Kind);
            WorkflowActionResult result;

            if (executor is null)
            {
                result = WorkflowActionResult.Permanent("NoExecutor", $"No executor is registered for action kind '{action.Kind}'.");
            }
            else
            {
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(_options.ActionTimeout);

                WorkflowActionContext context = new(
                    executionId,
                    workflow.Id,
                    watch.Id,
                    watch.RootPath,
                    action,
                    trigger,
                    attempt,
                    Guid.NewGuid().ToString("N"));
                try
                {
                    result = await executor.ExecuteAsync(context, timeout.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (OperationCanceledException)
                {
                    result = WorkflowActionResult.Retryable("TimedOut", $"Action exceeded the {_options.ActionTimeout.TotalSeconds:0}s timeout.");
                }
                catch (Exception exception)
                {
                    result = WorkflowActionResult.Retryable("Faulted", exception.Message);
                }
            }

            results.Add(new WorkflowPreviewStepResult(
                action.Id,
                action.Name,
                action.Kind,
                result.Outcome,
                result.ResultCode,
                result.Message));

            if (!result.IsSuccess)
            {
                break;
            }
        }

        return new WorkflowPreviewResult(results);
    }
}
