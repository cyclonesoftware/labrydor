using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring;

/// <summary>
/// A point-in-time view of a monitoring session's health, suitable for local health
/// reporting and diagnostics without exposing any provider implementation detail.
/// </summary>
public sealed record MonitorHealthSnapshot(
    WatchId WatchId,
    string Provider,
    MonitorSessionState State,
    MonitorContinuityStatus Continuity,
    long ObservedEventCount,
    DateTimeOffset? LastEventAtUtc,
    string? FaultReason,
    DateTimeOffset SnapshotAtUtc);
