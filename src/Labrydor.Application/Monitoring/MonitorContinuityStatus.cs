namespace Labrydor.Application.Monitoring;

/// <summary>
/// Describes whether a monitoring provider currently believes it is observing every
/// filesystem change for a watch, or whether a gap may have occurred and reconciliation
/// is required.
/// </summary>
public enum MonitorContinuityStatus
{
    Unknown = 0,
    Continuous = 1,
    Degraded = 2,
    Lost = 3
}
