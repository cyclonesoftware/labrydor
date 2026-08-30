namespace Labrydor.Application.Workflows.Actions;

/// <summary>
/// A structured, auditable result of a single action attempt. <see cref="ResultCode"/> is a stable,
/// machine-readable code (for example <c>Copied</c>, <c>SourceMissing</c>, <c>TimedOut</c>) and
/// <see cref="Message"/> is human-readable detail.
/// </summary>
public sealed record WorkflowActionResult(
    WorkflowActionOutcome Outcome,
    string ResultCode,
    string? Message = null)
{
    public bool IsSuccess => Outcome == WorkflowActionOutcome.Succeeded;

    public static WorkflowActionResult Succeeded(string resultCode, string? message = null)
        => new(WorkflowActionOutcome.Succeeded, resultCode, message);

    public static WorkflowActionResult Retryable(string resultCode, string? message = null)
        => new(WorkflowActionOutcome.RetryableFailure, resultCode, message);

    public static WorkflowActionResult Permanent(string resultCode, string? message = null)
        => new(WorkflowActionOutcome.PermanentFailure, resultCode, message);
}
