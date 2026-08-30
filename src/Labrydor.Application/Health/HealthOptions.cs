namespace Labrydor.Application.Health;

/// <summary>Thresholds that turn queue depth into warning or degraded health.</summary>
public sealed record HealthOptions
{
    /// <summary>Pending raw events at or above this count produce a queue-pressure warning.</summary>
    public int QueueWarningPendingCount { get; init; } = 100;

    /// <summary>Pending raw events at or above this count produce degraded (critical) queue pressure.</summary>
    public int QueueCriticalPendingCount { get; init; } = 1000;

    /// <summary>
    /// Claimed-but-not-finished events at or above this count are treated as a processing backlog
    /// (stuck claims after a crash or a stalled handler).
    /// </summary>
    public int QueueWarningProcessingCount { get; init; } = 50;
}
