namespace Labrydor.Application.Monitoring.Polling;

/// <summary>
/// Provider-level configuration for the polling monitor. Recursion and interval are provider
/// defaults for now; per-watch overrides can be layered on later without changing the contract.
/// </summary>
public sealed class PollingMonitorOptions
{
    private TimeSpan _interval = TimeSpan.FromSeconds(5);
    private int _maxEntries = 100_000;

    /// <summary>How long to wait between directory scans.</summary>
    public TimeSpan Interval
    {
        get => _interval;
        init
        {
            if (value <= TimeSpan.Zero)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "Polling interval must be greater than zero.");
            }

            _interval = value;
        }
    }

    /// <summary>Whether subdirectories are scanned.</summary>
    public bool Recursive { get; init; } = true;

    /// <summary>
    /// Upper bound on entries scanned per cycle. Exceeding it means the scan cannot be trusted
    /// to be complete, so the cycle reports degraded continuity instead of producing a possibly
    /// wrong diff. Guards against unbounded memory on very large trees.
    /// </summary>
    public int MaxEntries
    {
        get => _maxEntries;
        init
        {
            if (value <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "MaxEntries must be greater than zero.");
            }

            _maxEntries = value;
        }
    }
}
