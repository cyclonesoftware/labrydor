namespace Labrydor.Domain.Watches.Filtering;

/// <summary>
/// Whether a matching filter admits or rejects an event. Exclude takes precedence over Include when
/// both match a candidate.
/// </summary>
public enum WatchFilterEffect
{
    Include = 1,
    Exclude = 2
}
