using Labrydor.Domain.Workflows;

namespace Labrydor.Application.Workflows;

/// <summary>
/// Bounds that keep an event storm from spawning unbounded work: how many executions are dispatched
/// and run per pass, how many run concurrently agent-wide, per-action-kind caps, and the per-action
/// timeout.
/// </summary>
public sealed record WorkflowSchedulerOptions
{
    /// <summary>Maximum ready logical events converted into executions per dispatch pass.</summary>
    public int DispatchBatchSize { get; init; } = 50;

    /// <summary>Maximum workflow executions advanced per run pass.</summary>
    public int RunBatchSize { get; init; } = 25;

    /// <summary>Maximum workflow executions advancing concurrently across the whole Agent.</summary>
    public int MaxConcurrentWorkflows { get; init; } = 4;

    /// <summary>Default maximum concurrent actions of any one kind.</summary>
    public int MaxConcurrentActionsPerKind { get; init; } = 4;

    /// <summary>Per-action-kind overrides for <see cref="MaxConcurrentActionsPerKind"/>.</summary>
    public IReadOnlyDictionary<WorkflowActionKind, int> ActionKindConcurrency { get; init; }
        = new Dictionary<WorkflowActionKind, int>(0);

    /// <summary>Maximum time a single action attempt may run before it is cancelled and retried.</summary>
    public TimeSpan ActionTimeout { get; init; } = TimeSpan.FromMinutes(2);

    public WorkflowRetryOptions Retry { get; init; } = new();

    public int ConcurrencyLimitFor(WorkflowActionKind kind)
        => ActionKindConcurrency.TryGetValue(kind, out int limit) && limit > 0
            ? limit
            : MaxConcurrentActionsPerKind;
}
