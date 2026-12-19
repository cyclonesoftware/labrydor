using Labrydor.Domain.Watches;

namespace Labrydor.Application.Monitoring;

/// <summary>Point-in-time view of one watch's monitor session for health, logging, and tests.</summary>
public sealed record WatchSessionSnapshot(
    WatchId WatchId,
    string Name,
    string RootPath,
    bool Paused,
    MonitorSessionState? SessionState,
    string? Provider,
    string? FaultCode,
    string? FaultReason);
