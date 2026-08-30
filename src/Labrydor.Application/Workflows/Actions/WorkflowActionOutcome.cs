namespace Labrydor.Application.Workflows.Actions;

/// <summary>How an action attempt concluded, driving the engine's retry decision.</summary>
public enum WorkflowActionOutcome
{
    /// <summary>The action completed successfully.</summary>
    Succeeded = 1,

    /// <summary>The action failed but may succeed on a later attempt (for example a transient I/O error).</summary>
    RetryableFailure = 2,

    /// <summary>The action failed in a way that will not be fixed by retrying (for example invalid input).</summary>
    PermanentFailure = 3
}
