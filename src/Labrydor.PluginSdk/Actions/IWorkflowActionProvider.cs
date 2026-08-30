namespace Labrydor.PluginSdk.Actions;

/// <summary>How a provided action attempt concluded.</summary>
public enum ActionOutcomeKind
{
    Succeeded = 1,
    RetryableFailure = 2,
    PermanentFailure = 3
}

/// <summary>
/// The SDK-neutral input to a provided action: the triggering event and the action's parameters. Paths
/// are supplied as strings so a provider carries no dependency on Labrydor's domain model.
/// </summary>
public sealed record ActionRequest(
    string ActionKind,
    IReadOnlyDictionary<string, string> Parameters,
    string TriggerPath,
    string? PreviousPath,
    string EventKind,
    string WatchRootPath,
    string? CorrelationId,
    int Attempt);

/// <summary>A structured, auditable result of a provided action attempt.</summary>
public sealed record ActionOutcome(ActionOutcomeKind Kind, string ResultCode, string? Message = null)
{
    public static ActionOutcome Succeeded(string resultCode, string? message = null)
        => new(ActionOutcomeKind.Succeeded, resultCode, message);

    public static ActionOutcome Retryable(string resultCode, string? message = null)
        => new(ActionOutcomeKind.RetryableFailure, resultCode, message);

    public static ActionOutcome Permanent(string resultCode, string? message = null)
        => new(ActionOutcomeKind.PermanentFailure, resultCode, message);
}

/// <summary>
/// A provider that executes one kind of workflow action, identified by <see cref="ActionKind"/>.
/// Implementations must honor cancellation and translate expected failures into an
/// <see cref="ActionOutcome"/> rather than throwing.
/// </summary>
public interface IWorkflowActionProvider : ILabrydorProvider
{
    string ActionKind { get; }

    Task<ActionOutcome> ExecuteAsync(ActionRequest request, CancellationToken cancellationToken);
}
