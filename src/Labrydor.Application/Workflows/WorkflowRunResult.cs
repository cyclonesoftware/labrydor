namespace Labrydor.Application.Workflows;

/// <summary>Summary of one workflow run pass.</summary>
public sealed record WorkflowRunResult(
    int Advanced,
    int Succeeded,
    int Failed,
    int WaitingForRetry);
