namespace Labrydor.Application.Workflows;

/// <summary>Summary of one dispatch pass over ready logical events.</summary>
public sealed record WorkflowDispatchResult(
    int Considered,
    int Dispatched,
    int Filtered,
    int Skipped,
    int Failed);
