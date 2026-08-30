namespace Labrydor.Application.Workflows;

/// <summary>
/// Pure exponential-backoff delay calculation, isolated so the schedule is deterministic and testable.
/// Attempt 1 uses the initial delay; each further attempt multiplies by the backoff factor, capped at
/// the maximum delay.
/// </summary>
public static class RetryDelayCalculator
{
    public static TimeSpan CalculateDelay(WorkflowRetryOptions options, int attempt)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (attempt < 1)
        {
            attempt = 1;
        }

        double seconds = options.InitialDelay.TotalSeconds * Math.Pow(options.BackoffFactor, attempt - 1);

        if (double.IsNaN(seconds) || double.IsInfinity(seconds) || seconds > options.MaxDelay.TotalSeconds)
        {
            return options.MaxDelay;
        }

        return TimeSpan.FromSeconds(seconds);
    }
}
