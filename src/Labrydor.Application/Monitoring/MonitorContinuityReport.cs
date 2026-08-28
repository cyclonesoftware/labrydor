using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring;

/// <summary>
/// A continuity signal raised by a monitoring provider. A transition away from
/// <see cref="MonitorContinuityStatus.Continuous"/> indicates that events may have been
/// missed and that reconciliation should run for the watch.
/// </summary>
public sealed record MonitorContinuityReport(
    WatchId WatchId,
    MonitorContinuityStatus Status,
    string? Reason,
    DateTimeOffset ObservedAtUtc);
