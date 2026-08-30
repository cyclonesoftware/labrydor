namespace Labrydor.Application.Workflows;

/// <summary>
/// Per-action retry policy. Retries use exponential backoff bounded by <see cref="MaxDelay"/>, and a
/// retryable failure becomes permanent once <see cref="MaxAttempts"/> attempts have been made.
/// </summary>
public sealed record WorkflowRetryOptions
{
    public int MaxAttempts { get; init; } = 3;

    public TimeSpan InitialDelay { get; init; } = TimeSpan.FromSeconds(5);

    public double BackoffFactor { get; init; } = 2.0;

    public TimeSpan MaxDelay { get; init; } = TimeSpan.FromMinutes(5);
}
