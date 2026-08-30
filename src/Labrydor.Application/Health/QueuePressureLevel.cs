namespace Labrydor.Application.Health;

/// <summary>
/// Queue depth relative to configured warning and critical thresholds. Critical is a subset of
/// warning: a critical queue is always also a warning condition for operators.
/// </summary>
public enum QueuePressureLevel
{
    None = 0,
    Warning = 1,
    Critical = 2
}
