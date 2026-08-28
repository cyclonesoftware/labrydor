using Labrydor.Application.Monitoring;

namespace Labrydor.Infrastructure.Monitoring.Polling;

/// <summary>
/// Result of a single polling cycle, returned so callers (and tests) can observe what a scan
/// concluded without inspecting the sink.
/// </summary>
public sealed record PollCycleOutcome(
    MonitorContinuityStatus Continuity,
    int ChangeCount,
    bool BaselineEstablished);
