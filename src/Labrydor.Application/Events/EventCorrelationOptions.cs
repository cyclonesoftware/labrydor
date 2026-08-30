namespace Labrydor.Application.Events;

public sealed record EventCorrelationOptions
{
    public TimeSpan DebounceWindow { get; init; } = TimeSpan.FromSeconds(1);

    public TimeSpan ReadinessRetryInterval { get; init; } = TimeSpan.FromSeconds(1);

    public int ReadinessBatchSize { get; init; } = 100;
}
